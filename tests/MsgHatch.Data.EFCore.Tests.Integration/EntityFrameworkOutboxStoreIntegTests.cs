using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Data.EFCore.Tests.Integration;

public sealed class EntityFrameworkOutboxStoreIntegTests(SqlServerFixture server)
    : OutboxStoreTestsBase<EntityFrameworkOutboxStore>(
        StoreRoles.OfOutbox(new EntityFrameworkOutboxStore(server.Database("outbox").Contexts, new MsgHatchJson(TestContentTypes.ARegistry()))),
        static (store, key) => store.For(key),
        _ => new EntityFrameworkOutboxStoreTestData(server.Database("outbox")))
{
    private const string _isoTime = "2030-01-01T00:00:00.0000000Z";

    private const string _indexAccessOfTheCachedCancelWrites = """
        WITH XMLNAMESPACES (DEFAULT 'http://schemas.microsoft.com/sqlserver/2004/07/showplan')
        SELECT CONCAT(access.op.value('@PhysicalOp', 'nvarchar(60)'), ' ', REPLACE(REPLACE(access.op.value('(IndexScan/Object/@Index)[1]', 'nvarchar(130)'), '[', ''), ']', ''))
        FROM sys.dm_exec_query_stats AS stats
        CROSS APPLY sys.dm_exec_sql_text(stats.sql_handle) AS statement
        CROSS APPLY sys.dm_exec_query_plan(stats.plan_handle) AS cached
        CROSS APPLY cached.query_plan.nodes('//RelOp[IndexScan]') AS access(op)
        WHERE cached.dbid = DB_ID() AND statement.text LIKE N'%UPDATE%[[]Tries]%' AND statement.text LIKE N'%[[]Status] = ''Pending''%'
        """;

    private TestDatabase Database => server.Database("outbox");

    [Fact]
    public async Task AddAsync_MessageWithNoTenantAndATrace_WritesTheEnumValuesAsTextTheFlagsAsAnIntegerAnEmptyTenantAndTheTraceType_D375()
    {
        // Arrange
        var message = AMessage(TenantKey.None) with { Trace = new TestTrace("reason") };

        // Act
        await TenantStore(TenantKey.None).AddAsync([message], Ct);

        // Assert
        Assert.Equal(
            ["", "Pending", _isoTime, _isoTime, null, "User", "0", "Trace:Test@1", "[]"],
            Assert.Single(await Database.RowsAsync(
                "SELECT TenantId, Status, CreatedAtUtc, NextTryAtUtc, LeaseUntilUtc, TargetKind, Flags, TraceType, Tries FROM [msghatch].[Outbox]", Ct)));
    }

    [Fact]
    public async Task AddAsync_BatchOfThreeMessages_NumbersTheRowsInTheOrderOfTheBatch()
    {
        // Arrange
        OutgoingMessage[] batch = [AMessage(T1), AMessage(T1), AMessage(T1)];

        // Act
        await TenantStore(T1).AddAsync(batch, Ct);

        // Assert
        Assert.Equal(
            batch.Select(static message => new[] { message.Delivery.Id.ToString("D") }),
            await Database.RowsAsync("SELECT Id FROM [msghatch].[Outbox] ORDER BY Sequence", Ct));
    }

    [Fact]
    public async Task SetChannelDownAsync_ReasonErrors_WritesTheStateRowWithTheEnumValuesAndTheTimes()
    {
        // Arrange
        const int errorCode = 503;
        const string errorName = "Unavailable";
        var down = new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Errors,
            SinceUtc = Now,
            NextCheckAtUtc = Now,
            ErrorCode = errorCode,
            ErrorName = errorName,
            Note = null,
        };

        // Act
        await Store.SetChannelDownAsync(down, Ct);

        // Assert
        Assert.Equal(
            [TestChannel.Id.Name, "1", "Down", _isoTime, null, null, "Errors", _isoTime, $"{errorCode}", errorName, null],
            Assert.Single(await Database.RowsAsync(
                "SELECT Channel, Version, Kind, SinceUtc, PreviousKind, PreviousDurationMs, Reason, NextCheckAtUtc, ErrorCode, ErrorName, Note FROM [msghatch].[ChannelState]",
                Ct)));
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
            Assert.Single(await Database.RowsAsync(
                "SELECT Version, Kind, PreviousKind, PreviousDurationMs, Reason, NextCheckAtUtc FROM [msghatch].[ChannelState] WHERE Version = 2", Ct)));
    }

    [Fact]
    public async Task ClaimDueAsync_SecondStoreOnTheSameDatabase_ClaimsTheMessageOfTheFirstStore()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var second = new EntityFrameworkOutboxStore(Database.Contexts, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var result = await second.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task RecordTryAsync_TryNumberThatIsAlreadyRecorded_ChangesNoRowAndKeepsOneJsonArray()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var publishTry = new PublishTry
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = 1,
            StartedAtUtc = Now,
            FinishedAtUtc = Now.AddSeconds(1),
            Outcome = PublishOutcome.TransientError,
            ProviderMessageId = null,
            ErrorCode = 429,
            ErrorName = "RateLimited",
            ErrorMessage = null,
        };
        await Store.RecordTryAsync(message, publishTry, Now.AddMinutes(1), Ct);
        var row = await RowOfAsync(message);

        // Act
        var error = await Store.RecordTryAsync(message, publishTry, Now.AddMinutes(1), Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal(row, await RowOfAsync(message));
        Assert.Equal(
            ["1", "1"],
            Assert.Single(await Database.RowsAsync("SELECT ISJSON(Tries), (SELECT COUNT(*) FROM OPENJSON(Tries)) FROM [msghatch].[Outbox]", Ct)));
    }

    [Fact]
    public async Task ClaimDueAsync_ClaimOfMaxCountRows_GivesNowAsTheNextDueTimeBecauseMoreRowsCanBeDue()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await AddAsync(AMessage(T1, nextTryAtUtc: Now.AddSeconds(5)));

        // Act
        var result = await ClaimAsync(maxCount: 1);

        // Assert
        Assert.Equal((1, (DateTime?)Now), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
    }

    [Fact]
    public async Task ClaimDueAsync_TwentyMessagesWithTheSameDueTime_ClaimsThemInTheOrderOfTheirAdd()
    {
        // Arrange
        OutgoingMessage[] messages = [.. Enumerable.Range(0, 20).Select(_ => AMessage(T1))];
        await TenantStore(T1).AddAsync(messages, Ct);

        // Act
        var result = await ClaimAsync(maxCount: 20);

        // Assert
        Assert.Equal(messages.Select(static m => m.Delivery.Id), result.Value.Messages.Select(static m => m.Delivery.Id));
    }

    [Fact]
    public async Task ClaimDueAsync_RowWithANewerVersionThanTheCode_StaysPendingWithItsLeaseEndAsTheNextDueTime()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        await Database.ExecuteAsync($"UPDATE [msghatch].[Outbox] SET ContentVersion = 2 WHERE Id = '{message.Delivery.Id:D}'", Ct);

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((0, (DateTime?)Now.AddSeconds(30)), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
        Assert.Equal(
            ["Pending", "2030-01-01T00:00:30.0000000Z"],
            Assert.Single(await Database.RowsAsync("SELECT Status, NextTryAtUtc FROM [msghatch].[Outbox]", Ct)));
    }

    [Fact]
    public async Task QueryAsync_ClaimedMessage_GivesEachTimeWithTheKindUtc()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await ClaimAsync();

        // Act
        var page = await TenantStore(T1).QueryAsync(new OutboxQuery(), Ct);

        // Assert
        var delivery = Assert.Single(page.Value.Items).Delivery;
        Assert.Equal([DateTimeKind.Utc, DateTimeKind.Utc, DateTimeKind.Utc], [delivery.CreatedAtUtc.Kind, delivery.NextTryAtUtc.Kind, delivery.LeaseUntilUtc!.Value.Kind]);
    }

    [Fact]
    public async Task CancelAsync_PendingMessage_WritesItsRowThroughASeekOfThePrimaryKeyOnly_D621()
    {
        // Arrange
        OutgoingMessage[] messages = [.. Enumerable.Range(0, 20).Select(_ => AMessage(T1))];
        await TenantStore(T1).AddAsync(messages, Ct);
        await TenantStore(T1).CancelAsync([messages[7].Delivery.Id], Now, Ct);

        // Act
        var access = await Database.RowsAsync(_indexAccessOfTheCachedCancelWrites, Ct);

        // Assert
        Assert.Equal(["Clustered Index Seek PK_Outbox"], access.Select(static row => row[0]).Distinct());
    }

    private async Task<string?[]> RowOfAsync(OutgoingMessage message) =>
        Assert.Single(await Database.RowsAsync($"SELECT * FROM [msghatch].[Outbox] WHERE Id = '{message.Delivery.Id:D}'", Ct));
}
