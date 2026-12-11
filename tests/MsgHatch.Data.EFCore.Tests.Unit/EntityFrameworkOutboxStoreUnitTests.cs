using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Data.EFCore.DependencyInjection;
using MsgHatch.Data.EFCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Data.EFCore.Tests.Unit;

/// <summary>The outbox contract on the EF Core SQLite provider, which has no claim statement, so the store claims with LINQ (D318).</summary>
public sealed class EntityFrameworkOutboxStoreUnitTests : OutboxStoreTestsBase<EntityFrameworkOutboxStore>
{
    private readonly SqliteTestDatabase _database;

    public EntityFrameworkOutboxStoreUnitTests()
        : this(new SqliteTestDatabase())
    {
    }

    private EntityFrameworkOutboxStoreUnitTests(SqliteTestDatabase database)
        : base(
            StoreRoles.OfOutbox(new EntityFrameworkOutboxStore(database.Contexts, new MsgHatchJson(TestContentTypes.ARegistry()))),
            static (store, key) => store.For(key),
            _ => new EntityFrameworkOutboxStoreTestData(database))
    {
        _database = database;
    }

    [Fact]
    public async Task CheckHealthAsync_DatabaseWithNoTable_GivesUnavailable_D441()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        _database.Execute("DROP TABLE Outbox");

        // Act
        var error = await Store.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task AddAsync_MessageWithNoTenantAndATrace_WritesTheEnumValuesAsTextTheFlagsAsAnIntegerAnEmptyTenantTheTraceTypeAndNoTries_D375()
    {
        // Arrange
        var message = AMessage(TenantKey.None) with { Trace = new TestTrace("reason") };

        // Act
        await TenantStore(TenantKey.None).AddAsync([message], Ct);

        // Assert
        Assert.Equal(
            ["", "Pending", "2030-01-01 00:00:00", null, "User", "0", "Trace:Test@1", "[]", null, null],
            Assert.Single(_database.Rows(
                "SELECT TenantId, Status, NextTryAtUtc, LeaseUntilUtc, TargetKind, Flags, TraceType, Tries, ClaimToken, ClaimedDueAtUtc FROM Outbox")));
    }

    [Fact]
    public async Task AddAsync_BatchWithAStoredIdInTheMiddle_AddsTheOtherMessagesInTheOrderOfTheBatch()
    {
        // Arrange
        var stored = await AddAsync(AMessage(T1));
        OutgoingMessage[] batch = [AMessage(T1), stored, AMessage(T1)];

        // Act
        var error = await TenantStore(T1).AddAsync(batch, Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal(
            [[stored.Delivery.Id.ToString("D")], [batch[0].Delivery.Id.ToString("D")], [batch[2].Delivery.Id.ToString("D")]],
            _database.Rows("SELECT Id FROM Outbox ORDER BY Sequence"));
    }

    [Fact]
    public async Task AddAsync_MessageOfAnUnregisteredType_ReturnsSerializationFailedAndAddsNothingOfTheBatch()
    {
        // Arrange
        OutgoingMessage[] batch = [AMessage(T1), AMessage(T1) with { ContentType = "Test:Unknown" }];

        // Act
        var error = await TenantStore(T1).AddAsync(batch, Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, error?.Type);
        Assert.Empty(await TestData.GetStoredAsync(Ct));
    }

    [Fact]
    public async Task ClaimDueAsync_DueMessage_WritesTheClaimTokenAndTheDueTimeBeforeTheClaim()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1, nextTryAtUtc: Now.AddSeconds(-5)));

        // Act
        await ClaimAsync();

        // Assert
        var row = Assert.Single(_database.Rows($"SELECT ClaimToken, ClaimedDueAtUtc, NextTryAtUtc, LeaseUntilUtc FROM Outbox WHERE Id = '{message.Delivery.Id:D}'"));
        Assert.Equal(
            (36, "2029-12-31 23:59:55", "2030-01-01 00:00:30", "2030-01-01 00:00:30"),
            (row[0]!.Length, row[1], row[2], row[3]));
    }

    [Fact]
    public async Task ClaimDueAsync_FirstCandidatesThatAnotherDispatcherTookFirst_ClaimsTheNextDueMessagesOfTheChannel()
    {
        // Arrange
        var interceptor = new FirstClaimUpdateInterceptor(_database, "UPDATE Outbox SET NextTryAtUtc = '2030-01-01 00:00:30' WHERE Sequence <= 2");
        var store = new EntityFrameworkOutboxStore(
            _database.ContextsOf<MsgHatchDbContext>(o => o.AddInterceptors(interceptor)), new MsgHatchJson(TestContentTypes.ARegistry()));
        OutgoingMessage[] messages = [AMessage(T1), AMessage(T1), AMessage(T1), AMessage(T1)];
        await TenantStore(T1).AddAsync(messages, Ct);

        // Act
        var result = await store.ClaimDueAsync(TestChannel.Id, 2, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Equal(
            [messages[2].Delivery.Id, messages[3].Delivery.Id],
            result.Value.Messages.Select(static message => message.Delivery.Id));
    }

    [Fact]
    public async Task RecordTryAsync_TriesThatAPersonChangedIntoInvalidJson_ReturnsSerializationFailed()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        _database.Execute($"UPDATE Outbox SET Tries = '[not json' WHERE Id = '{message.Delivery.Id:D}'");
        var publishTry = new PublishTry
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = 1,
            StartedAtUtc = Now,
            FinishedAtUtc = Now,
            Outcome = PublishOutcome.Succeeded,
            ProviderMessageId = "provider-1",
            ErrorCode = null,
            ErrorName = null,
            ErrorMessage = null,
        };

        // Act
        var error = await Store.RecordTryAsync(message, publishTry, nextTryAtUtc: null, Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, error?.Type);
    }

    [Fact]
    public async Task ClaimDueAsync_RowWithAnEnvelopeThatIsNotJson_FailsTheRowAndClaimsTheOtherMessage()
    {
        // Arrange
        var unreadable = await AddAsync(AMessage(T1));
        var message = await AddAsync(AMessage(T1));
        _database.Execute($"UPDATE Outbox SET Content = '{{ not json' WHERE Id = '{unreadable.Delivery.Id:D}'");

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
        Assert.Equal(
            ["Failed", "SerializationFailed", null],
            Assert.Single(_database.Rows(
                $"SELECT Status, substr(LastError, 1, instr(LastError, ':') - 1), LeaseUntilUtc FROM Outbox WHERE Id = '{unreadable.Delivery.Id:D}'")));
    }

    [Fact]
    public async Task ClaimDueAsync_RowWithANewerVersionThanTheCode_StaysPendingWithItsLeaseEndAsTheNextDueTime()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        _database.Execute($"UPDATE Outbox SET ContentVersion = 2 WHERE Id = '{message.Delivery.Id:D}'");

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((0, (DateTime?)Now.AddSeconds(30)), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
        Assert.Equal(["Pending", "2030-01-01 00:00:30"], Assert.Single(_database.Rows("SELECT Status, NextTryAtUtc FROM Outbox")));
    }

    [Fact]
    public async Task ClaimDueAsync_DownRowWithAnUnknownReason_ReturnsSerializationFailed()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await Store.SetChannelDownAsync(
            new ChannelDown
            {
                Channel = TestChannel.Id,
                Reason = ChannelDownReason.Operator,
                SinceUtc = Now,
                NextCheckAtUtc = null,
                ErrorCode = null,
                ErrorName = null,
                Note = "maintenance",
            }, Ct);
        _database.Execute("UPDATE ChannelState SET Reason = 'Unknown'");

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, result.Failure?.Type);
    }

    [Fact]
    public async Task SetChannelUpAsync_DownChannel_WritesTheDurationOfTheDownStateAsWholeMilliseconds()
    {
        // Arrange
        await Store.SetChannelDownAsync(new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Errors,
            SinceUtc = Now,
            NextCheckAtUtc = Now,
            ErrorCode = 503,
            ErrorName = "Unavailable",
            Note = null,
        }, Ct);

        // Act
        await Store.SetChannelUpAsync(TestChannel.Id, reason: null, Now.AddMinutes(90), Ct);

        // Assert
        Assert.Equal(
            ["2", "Up", "Down", "5400000", null, null],
            Assert.Single(_database.Rows("SELECT Version, Kind, PreviousKind, PreviousDurationMs, Reason, NextCheckAtUtc FROM ChannelState WHERE Version = 2")));
    }

    [Fact]
    public async Task ClaimDueAsync_DatabaseThatDoesNotExist_ReturnsUnavailable()
    {
        // Arrange
        var missingDatabase = new FailingConnectionInterceptor();
        var store = new EntityFrameworkOutboxStore(
            new SqliteTestDatabase().ContextsOf<MsgHatchDbContext>(o => o.AddInterceptors(missingDatabase)), new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var result = await store.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, 1), (result.Failure?.Type, missingDatabase.Opens));
    }

    [Fact]
    public async Task ClaimDueAsync_CancelThatTheProviderReportsAsADatabaseException_ReturnsOperationCancelled_D385()
    {
        // Arrange
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var cancelledOpen = new FailingConnectionInterceptor(new SqliteException("Operation cancelled by user.", 0), cancel);
        var store = new EntityFrameworkOutboxStore(
            new SqliteTestDatabase().ContextsOf<MsgHatchDbContext>(o => o.AddInterceptors(cancelledOpen)), new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var result = await store.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), cancel.Token);

        // Assert
        Assert.Equal((FailureTypes.OperationCancelled, 1), (result.Failure?.Type, cancelledOpen.Opens));
    }

    [Fact]
    public async Task ClaimDueAsync_TimeoutOfTheConnectionPool_ReturnsUnavailable_D385()
    {
        // Arrange
        var poolTimeout = new FailingConnectionInterceptor(
            new InvalidOperationException("Timeout expired. The timeout period elapsed prior to obtaining a connection from the pool."));
        var store = new EntityFrameworkOutboxStore(
            new SqliteTestDatabase().ContextsOf<MsgHatchDbContext>(o => o.AddInterceptors(poolTimeout)), new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var result = await store.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, 1), (result.Failure?.Type, poolTimeout.Opens));
    }

    [Fact]
    public async Task ClaimDueAsync_TableThatDoesNotExist_ReturnsUnavailable()
    {
        // Arrange
        _database.Execute("DROP TABLE Outbox");

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
    }

    [Fact]
    public async Task ClaimDueAsync_NewStoreInstanceOnTheSameStorage_GivesTheClaimCount2()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await ClaimAsync(); // the first instance claims, and ends with no record and no release, as a process that stops
        Time.Advance(TimeSpan.FromSeconds(31));
        var second = new EntityFrameworkOutboxStore(_database.Contexts, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var claimed = await second.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        var delivery = Assert.Single(claimed.Value.Messages).Delivery;
        Assert.Equal((2, 0), (delivery.ClaimCount, delivery.TryCount));
    }

    [Fact]
    public async Task PurgeAsync_1500FinishedMessagesAndTheMaxCount1200_Deletes1200In2Statements()
    {
        // Arrange
        var services = EntityFrameworkTestHost.CreateServices();
        services.AddMsgHatch().UseEntityFrameworkStores(o => o.UseSqlite(_database.ConnectionString));
        await using var host = services.Build();
        var store = new EntityFrameworkOutboxStore(host.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>(), new MsgHatchJson(TestContentTypes.ARegistry()));
        OutgoingMessage<TestEnvelope>[] finished = [.. Enumerable.Range(1, 1500).Select(minutes => WithATry(DeliveryStatus.Done, Now.AddMinutes(-minutes)))];
        await TenantStore(T1).AddAsync(finished, Ct);

        // Act
        var purged = await store.PurgeAsync(Now, maxCount: 1200, Ct);

        // Assert
        Assert.Equal(
            (1200, "300", 2),
            (purged.Value, _database.Rows("SELECT COUNT(*) FROM Outbox")[0][0],
                host.LogRecords().Count(static record => record.Id.Id == RelationalEventId.CommandExecuted.Id && record.Message.Contains("DELETE FROM", StringComparison.Ordinal))));
    }

    [Fact]
    public async Task PurgeAsync_MessagesWithATryAndWithNoTryOfThe3Statuses_DeletesEachOneBeforeTheLimit()
    {
        // Arrange
        var (before, after) = (Now.AddHours(-1), Now.AddHours(1));
        OutgoingMessage<TestEnvelope>[] finishedAfter =
        [
            WithATry(DeliveryStatus.Done, after), WithNoTry(DeliveryStatus.Done, after), WithATry(DeliveryStatus.Failed, after),
            WithNoTry(DeliveryStatus.Failed, after), WithATry(DeliveryStatus.Cancelled, after), WithNoTry(DeliveryStatus.Cancelled, after),
        ];
        OutgoingMessage<TestEnvelope>[] finishedBefore =
        [
            WithATry(DeliveryStatus.Done, before), WithNoTry(DeliveryStatus.Done, before), WithATry(DeliveryStatus.Failed, before),
            WithNoTry(DeliveryStatus.Failed, before), WithATry(DeliveryStatus.Cancelled, before), WithNoTry(DeliveryStatus.Cancelled, before),
        ];
        await TenantStore(T1).AddAsync([.. finishedAfter, .. finishedBefore], Ct);

        // Act
        var purged = await Store.PurgeAsync(Now, maxCount: 100, Ct);

        // Assert
        Assert.Equal(
            (6, string.Join(',', finishedAfter.Select(static message => message.Delivery.Id.ToString("D")).Order(StringComparer.Ordinal))),
            (purged.Value, string.Join(',', _database.Rows("SELECT Id FROM Outbox").Select(static row => row[0]).Order(StringComparer.Ordinal))));
    }

    /// <summary>A finished message with a try that finished at the time.</summary>
    private OutgoingMessage<TestEnvelope> WithATry(DeliveryStatus status, DateTime lastTryAtUtc) => Finished(AMessage(T1), status, lastTryAtUtc);

    /// <summary>A finished message with no try, created at the time, as a cancel of a pending message gives it.</summary>
    private OutgoingMessage<TestEnvelope> WithNoTry(DeliveryStatus status, DateTime createdAtUtc)
    {
        var message = Finished(AMessage(T1), status, lastTryAtUtc: null);
        return message with { Delivery = message.Delivery with { CreatedAtUtc = createdAtUtc } };
    }
}
