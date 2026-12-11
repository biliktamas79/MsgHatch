using Microsoft.Data.Sqlite;
using MsgHatch.Data.Sqlite.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Data.Sqlite.Tests.Unit;

public sealed class SqliteOutboxStoreUnitTests()
    : OutboxStoreTestsBase<SqliteOutboxStore>(
        StoreRoles.OfOutbox(new SqliteOutboxStore(TestDatabases.NewOptions().ConnectionString, new MsgHatchJson(TestContentTypes.ARegistry()))),
        static (store, key) => store.For(key),
        static store => new SqliteOutboxStoreTestData(store))
{
    private const string _isoTime = "2030-01-01T00:00:00.0000000Z";

    private const string _firstWriterChange = "UPDATE MsgHatchOutbox SET LastError = 'first writer'";

    public static TheoryData<int> UpgradeRounds => [.. Enumerable.Range(1, 20)];

    public static TheoryData<string, Func<IOutboxStore, CancellationToken, Task>> NullArgumentRows => new()
    {
        { "query", static (store, ct) => store.QueryAsync(null!, ct).AsTask() },
        { "query", static (store, ct) => store.CountAsync(null!, ct).AsTask() },
        { "ids", static (store, ct) => store.RetryAsync(null!, TestHost.Start.UtcDateTime, 0, ct).AsTask() },
        { "ids", static (store, ct) => store.CancelAsync(null!, TestHost.Start.UtcDateTime, ct).AsTask() },
    };

    [Theory]
    [MemberData(nameof(NullArgumentRows))]
    public async Task TenantStoreMethod_NullArgument_ThrowsArgumentNullExceptionBeforeTheDatabase_D385(
        string parameter, Func<IOutboxStore, CancellationToken, Task> call)
    {
        // Arrange
        var store = TenantStore(T1);

        // Act
        var exception = await Record.ExceptionAsync(() => call(store, Ct));

        // Assert
        Assert.Equal(parameter, Assert.IsType<ArgumentNullException>(exception).ParamName);
    }

    [Fact]
    public async Task CheckHealthAsync_DatabaseWithNoTable_GivesUnavailable_D441()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        TestDatabases.Execute(Store.ConnectionString, "DROP TABLE MsgHatchOutbox");

        // Act
        var error = await Store.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task AddAsync_ReadOnlyDatabase_GivesRejected_D385()
    {
        // Arrange
        await TenantStore(T1).AddAsync([AMessage(T1)], Ct);
        var readOnly = new SqliteOutboxStore(
            $"{Store.ConnectionString};Mode=ReadOnly;Pooling=False", new MsgHatchJson(TestContentTypes.ARegistry())); // read-only

        // Act
        var error = await readOnly.For(T1).AddAsync([AMessage(T1)], Ct);

        // Assert
        Assert.Equal(FailureTypes.Rejected, error?.Type);
    }

    [Fact]
    public async Task AddAsync_FileThatIsNotADatabase_GivesSerializationFailed_D385()
    {
        // Arrange
        using var folder = new TenantDatabaseFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.FolderPath, "text.db"), new string('x', 1024), Ct); // not a database
        var store = new SqliteOutboxStore(
            $"{folder.ConnectionStringOf("text.db")};Pooling=False", new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var error = await store.For(T1).AddAsync([AMessage(T1)], Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, error?.Type);
    }

    [Fact]
    public async Task AddAsync_CancelledToken_ReturnsOperationCancelledAndWritesNothing()
    {
        // Arrange
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancelled.CancelAsync();

        // Act
        var error = await TenantStore(T1).AddAsync([AMessage(T1)], cancelled.Token);

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled, error?.Type);
        Assert.Empty(await TestData.GetStoredAsync(Ct));
    }

    [Fact]
    public async Task AddAsync_FirstConnection_CreatesThePartialIndexThatGivesTheFinishedMessagesInTheOrderOfThePurge_D385()
    {
        // Arrange
        const string planOfThePurgeOrder = """
            EXPLAIN QUERY PLAN SELECT Sequence FROM MsgHatchOutbox
            WHERE Status IN ('Done', 'Failed', 'Cancelled') AND COALESCE(LastTryAtUtc, CreatedAtUtc) < '2030-01-02'
            ORDER BY COALESCE(LastTryAtUtc, CreatedAtUtc) LIMIT 10
            """;

        // Act
        await TenantStore(T1).AddAsync([AMessage(T1)], Ct);

        // Assert
        Assert.Equal(
            ["SEARCH MsgHatchOutbox USING INDEX IX_MsgHatchOutbox_Purge (<expr><?)"],
            TestDatabases.Rows(Store.ConnectionString, planOfThePurgeOrder).Select(static row => row[3]));
    }

    [Fact]
    public async Task AddAsync_FirstConnection_CreatesTheIndexesOfTheInboxAndTheOutboxWithNoIndexOnTheFlags_D375()
    {
        // Arrange
        const string indexes = """SELECT name FROM sqlite_master WHERE type = 'index' AND name LIKE 'IX\_%' ESCAPE '\' ORDER BY name""";

        // Act
        await TenantStore(T1).AddAsync([AMessage(T1)], Ct);

        // Assert
        Assert.Equal(
            ["IX_MsgHatchInbox_Created", "IX_MsgHatchInbox_Due", "IX_MsgHatchOutbox_Created", "IX_MsgHatchOutbox_Due", "IX_MsgHatchOutbox_Purge",
                "IX_MsgHatchOutbox_Source", "IX_MsgHatchOutbox_Target"],
            TestDatabases.Rows(Store.ConnectionString, indexes).Select(static row => row[0]));
    }

    [Fact]
    public async Task AddAsync_MessageWithNoTenantAndATrace_WritesTheTimesTheEnumValuesAsTextTheFlagsAsAnIntegerAndAnEmptyTenant_D375()
    {
        // Arrange
        var message = AMessage(TenantKey.None) with { Trace = new TestTrace("reason") };

        // Act
        await TenantStore(TenantKey.None).AddAsync([message], Ct);

        // Assert
        Assert.Equal(
            ["", "Pending", _isoTime, _isoTime, null, "User", "0", "integer", "Trace:Test@1", "[]"],
            Assert.Single(TestDatabases.Rows(
                Store.ConnectionString,
                "SELECT TenantId, Status, CreatedAtUtc, NextTryAtUtc, LeaseUntilUtc, TargetKind, Flags, typeof(Flags), TraceType, Tries FROM MsgHatchOutbox")));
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
            batch.Select(static (message, index) => new[] { $"{index + 1}", message.Delivery.Id.ToString("D") }),
            TestDatabases.Rows(Store.ConnectionString, "SELECT Sequence, Id FROM MsgHatchOutbox ORDER BY Sequence"));
    }

    [Fact]
    public async Task SetChannelDownAsync_ReasonErrors_WritesTheStateRowWithTheEnumValuesAndTheTimesAsText()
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
            Assert.Single(TestDatabases.Rows(Store.ConnectionString, "SELECT * FROM MsgHatchChannelState")));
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
            [["2", "Up", "Down", "5400000", null, null]],
            TestDatabases.Rows(
                Store.ConnectionString, "SELECT Version, Kind, PreviousKind, PreviousDurationMs, Reason, NextCheckAtUtc FROM MsgHatchChannelState WHERE Version = 2"));
    }

    [Fact]
    public async Task SetChannelDownAsync_DatabaseWithADownRowOfPhase31_AddsTheStateTableAndReadsNoDownState()
    {
        // Arrange
        const string note = "new";
        TestDatabases.Execute(Store.ConnectionString, $"""
            {TestDatabases.SchemaVersion1}
            CREATE TABLE MsgHatchChannelDown (
                Channel TEXT PRIMARY KEY, Reason TEXT, SinceUtc TEXT, NextCheckAtUtc TEXT, ErrorCode INTEGER, ErrorName TEXT, Note TEXT);
            INSERT INTO MsgHatchChannelDown VALUES ('{TestChannel.Id.Name}', 'Operator', '{_isoTime}', NULL, NULL, NULL, 'maintenance');
            """);
        var down = new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Operator,
            SinceUtc = Now,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = note,
        };

        // Act
        var before = await Store.GetDownChannelsAsync(Ct);
        var added = await Store.SetChannelDownAsync(down, Ct);

        // Assert
        Assert.Empty(before.Value);
        Assert.True(added.Value);
        Assert.Equal(note, Assert.Single((await Store.GetDownChannelsAsync(Ct)).Value).Note);
    }

    [Fact]
    public async Task ClaimDueAsync_SecondStoreOnTheSameDatabase_ClaimsTheMessageOfTheFirstStore()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var second = new SqliteOutboxStore(Store.ConnectionString, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var result = await second.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task GetDownChannelsAsync_SecondStoreOnTheSameDatabase_ReturnsTheDownStateOfTheFirstStore()
    {
        // Arrange
        var down = new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Operator,
            SinceUtc = Now,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = "maintenance",
        };
        await Store.SetChannelDownAsync(down, Ct);
        var second = new SqliteOutboxStore(Store.ConnectionString, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var result = await second.GetDownChannelsAsync(Ct);

        // Assert
        Assert.Equal([down], result.Value);
    }

    [Fact]
    public async Task ClaimDueAsync_NothingDueWhileAnotherConnectionHoldsAWriteTransaction_CompletesWithNoWriteLock()
    {
        // Arrange
        var later = Now.AddMinutes(1);
        await AddAsync(AMessage(T1, nextTryAtUtc: later));
        using var firstWriter = TestDatabases.HoldWrite(Store.ConnectionString, _firstWriterChange);

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((0, (DateTime?)later), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
    }

    [Fact]
    public async Task SetChannelDownAsync_VersionThatAnotherConnectionInsertsAfterTheRead_KeepsThatRowAndAddsNoRow()
    {
        // Arrange
        await Store.GetDownChannelsAsync(Ct);
        using var firstWriter = TestDatabases.HoldWrite(
            Store.ConnectionString,
            $"INSERT INTO MsgHatchChannelState VALUES ('Test', 1, 'Down', '{_isoTime}', NULL, NULL, 'Operator', NULL, NULL, NULL, 'first writer')");
        var change = Task.Run(
            () => Store.SetChannelDownAsync(new ChannelDown
            {
                Channel = TestChannel.Id,
                Reason = ChannelDownReason.Errors,
                SinceUtc = Now,
                NextCheckAtUtc = Now,
                ErrorCode = 503,
                ErrorName = "Unavailable",
                Note = null,
            }, Ct).AsTask(), Ct);
        await Task.Delay(TimeSpan.FromMilliseconds(300), TimeProvider.System, Ct);

        // Act
        firstWriter.Commit();
        var added = await change;

        // Assert
        Assert.False(added.Value);
        Assert.Equal("first writer", Assert.Single((await Store.GetDownChannelsAsync(Ct)).Value).Note);
    }

    [Fact]
    public async Task AddAsync_WhileAnotherConnectionHoldsAWriteTransaction_WaitsAndCompletesAfterTheCommit()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        var message = AMessage(T1);
        using var firstWriter = TestDatabases.HoldWrite(Store.ConnectionString, _firstWriterChange);
        var add = Task.Run(() => TenantStore(T1).AddAsync([message], Ct).AsTask(), Ct);
        await Task.Delay(TimeSpan.FromMilliseconds(300), TimeProvider.System, Ct);
        var waited = !add.IsCompleted;

        // Act
        firstWriter.Commit();
        var error = await add;

        // Assert
        Assert.Equal((true, (Failure?)null), (waited, error));
        Assert.Equal(message.Delivery.Id, (await StoredAsync(message.Delivery.Id)).Delivery.Id);
    }

    [Fact]
    public async Task AddAsync_AnotherConnectionHoldsTheWriteLockFor30Ms_TakesAtMost120MsLongerThanAnAddWithNoLock()
    {
        // Arrange
        await AddAsync(AMessage(T1));

        // Act
        var adds = await AddsBehindAWriteLockOf30MsAsync(runs: 5);

        // Assert
        Assert.Equal([null, null, null, null, null], adds.Select(static add => add.Failure));
        Assert.InRange(
            adds.Min(static add => add.BehindTheLock) - adds.Min(static add => add.WithNoLock), TimeSpan.Zero, TimeSpan.FromMilliseconds(120));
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
        var row = RowOf(message);

        // Act
        var error = await Store.RecordTryAsync(message, publishTry, Now.AddMinutes(1), Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal(row, RowOf(message));
        Assert.Equal(["array", "1"], Assert.Single(TestDatabases.Rows(Store.ConnectionString, "SELECT json_type(Tries), json_array_length(Tries) FROM MsgHatchOutbox")));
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
    public async Task ClaimDueAsync_RowWithAnEnvelopeThatIsNotJson_FailsTheRowAndClaimsTheOtherMessage()
    {
        // Arrange
        var unreadable = await AddAsync(AMessage(T1));
        var message = await AddAsync(AMessage(T1));
        TestDatabases.Execute(Store.ConnectionString, $"UPDATE MsgHatchOutbox SET Content = '{{ not json' WHERE Id = '{unreadable.Delivery.Id:D}'");

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
        Assert.Equal(
            ["Failed", "SerializationFailed", null],
            Assert.Single(TestDatabases.Rows(
                Store.ConnectionString,
                $"SELECT Status, substr(LastError, 1, instr(LastError, ':') - 1), LeaseUntilUtc FROM MsgHatchOutbox WHERE Id = '{unreadable.Delivery.Id:D}'")));
    }

    [Fact]
    public async Task ClaimDueAsync_RowWithANewerVersionThanTheCode_StaysPendingWithItsLeaseEndAsTheNextDueTime()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        TestDatabases.Execute(Store.ConnectionString, $"UPDATE MsgHatchOutbox SET ContentVersion = 2 WHERE Id = '{message.Delivery.Id:D}'");

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((0, (DateTime?)Now.AddSeconds(30)), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
        Assert.Equal(["Pending", "2030-01-01T00:00:30.0000000Z"], Assert.Single(TestDatabases.Rows(Store.ConnectionString, "SELECT Status, NextTryAtUtc FROM MsgHatchOutbox")));
    }

    [Fact]
    public async Task ClaimDueAsync_DownRowWithAnUnknownReason_ReturnsSerializationFailed()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await Store.SetChannelDownAsync(new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Operator,
            SinceUtc = Now,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = "maintenance",
        }, Ct);
        TestDatabases.Execute(Store.ConnectionString, "UPDATE MsgHatchChannelState SET Reason = 'Unknown'");

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, result.Failure?.Type);
    }

    [Fact]
    public async Task ClaimDueAsync_DatabaseInAFolderThatDoesNotExist_ReturnsUnavailable()
    {
        // Arrange
        var missing = Path.Combine(Path.GetTempPath(), "msghatch-tests", Guid.NewGuid().ToString("N"), "msghatch.db");
        var store = new SqliteOutboxStore(
            new SqliteConnectionStringBuilder(Store.ConnectionString) { DataSource = missing }.ToString(), new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var result = await store.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
    }

    [Fact]
    public async Task ClaimDueAsync_FirstOperationOnADatabase_SetsTheWalJournalAndTheSchemaVersion2()
    {
        // Act
        await ClaimAsync();

        // Assert
        Assert.Equal(
            [["wal"], ["2"]],
            [.. TestDatabases.Rows(Store.ConnectionString, "PRAGMA journal_mode"), .. TestDatabases.Rows(Store.ConnectionString, "SELECT Version FROM MsgHatchSchema")]);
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

    private string?[] RowOf(OutgoingMessage message) =>
        Assert.Single(TestDatabases.Rows(Store.ConnectionString, $"SELECT * FROM MsgHatchOutbox WHERE Id = '{message.Delivery.Id:D}'"));

    /// <summary>
    /// In each run, adds one message with no lock, and then one message while another connection holds the write lock for
    /// 30 ms after the start of the add. Gives the result of the two adds, and the time of each add from its start. With no
    /// busy timeout (D342), <c>Microsoft.Data.Sqlite</c> sleeps 150 ms before its next try, so an add behind the lock takes at
    /// least 150 ms longer than an add with no lock. The commit of each add flushes the disk, and a load of the disk or of the
    /// machine makes an add longer. So the shortest add behind the lock, less the shortest add with no lock, shows the wait
    /// of SQLite. The other connection commits with no flush (<see cref="TestDatabases.HoldWrite"/>).
    /// </summary>
    private async Task<IReadOnlyList<(Failure? Failure, TimeSpan WithNoLock, TimeSpan BehindTheLock)>> AddsBehindAWriteLockOf30MsAsync(int runs)
    {
        List<(Failure?, TimeSpan, TimeSpan)> adds = [];
        for (var run = 0; run < runs; run++)
        {
            var withNoLock = await TimedAddAsync(started: null);
            using var firstWriter = TestDatabases.HoldWrite(Store.ConnectionString, _firstWriterChange);
            var addStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var add = Task.Run(() => TimedAddAsync(addStarted), Ct);
            await addStarted.Task;
            await Task.Delay(TimeSpan.FromMilliseconds(30), TimeProvider.System, Ct);
            firstWriter.Commit();
            var behindTheLock = await add;
            adds.Add((withNoLock.Failure ?? behindTheLock.Failure, withNoLock.Elapsed, behindTheLock.Elapsed));
        }

        return adds;
    }

    /// <summary>Adds one message, and gives the result and the time of the add from its start, which it signals to <paramref name="started"/>.</summary>
    private async Task<(Failure? Failure, TimeSpan Elapsed)> TimedAddAsync(TaskCompletionSource? started)
    {
        var message = AMessage(T1);
        var start = TimeProvider.System.GetTimestamp();
        started?.SetResult();
        var error = await TenantStore(T1).AddAsync([message], Ct);
        return (error, TimeProvider.System.GetElapsedTime(start));
    }

    [Fact]
    public async Task ClaimDueAsync_NewStoreInstanceOnTheSameStorage_GivesTheClaimCount2()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await ClaimAsync(); // the first instance claims, and ends with no record and no release, as a process that stops
        Time.Advance(TimeSpan.FromSeconds(31));
        var second = new SqliteOutboxStore(Store.ConnectionString, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var claimed = await second.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        var delivery = Assert.Single(claimed.Value.Messages).Delivery;
        Assert.Equal((2, 0), (delivery.ClaimCount, delivery.TryCount));
    }

    [Fact]
    public async Task Open_FileOfTheSchemaVersion1WithAStoredMessage_AddsTheColumnAndWritesTheVersion2()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        using var folder = new TenantDatabaseFolder();
        var version1 = folder.ConnectionStringOf("version1.db");
        TestDatabases.Execute(version1, TestDatabases.SchemaVersion1);
        TestDatabases.CopyRows(Store.ConnectionString, version1, "MsgHatchOutbox", TestDatabases.OutboxColumnsOfVersion1);
        var store = new SqliteOutboxStore(version1, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var claimed = await store.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        var versions = TestDatabases.Rows(version1, "SELECT Version FROM MsgHatchSchema ORDER BY Version");
        var columns = (TestDatabases.ColumnCount(version1, "MsgHatchInbox", "ClaimCount"), TestDatabases.ColumnCount(version1, "MsgHatchOutbox", "ClaimCount"));
        var delivery = Assert.Single(claimed.Value.Messages).Delivery;
        Assert.Equal([["1"], ["2"]], versions);
        Assert.Equal((("1", "1"), message.Delivery.Id, 1), (columns, delivery.Id, delivery.ClaimCount));
    }

    [Theory]
    [MemberData(nameof(UpgradeRounds))]
    public async Task Open_TwoStoresOnAFileOfTheVersion1AtTheSameTime_UpgradeItOneTime(int round)
    {
        // Arrange
        using var folder = new TenantDatabaseFolder();
        var version1 = folder.ConnectionStringOf("version1.db");
        TestDatabases.Execute(version1, TestDatabases.SchemaVersion1);
        var json = new MsgHatchJson(TestContentTypes.ARegistry());
        var secondConnectionString = $"{version1};Pooling=True";
        SqliteOutboxStore[] stores = [new(version1, json), new(secondConnectionString, json)]; // 2 connection strings of one file, as 2 processes share no schema state

        // Act
        var claims = await Task.WhenAll(stores.Select(store =>
            Task.Run(() => store.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct).AsTask(), Ct)));

        // Assert
        var versions = TestDatabases.Rows(version1, "SELECT Version FROM MsgHatchSchema ORDER BY Version");
        var columns = (TestDatabases.ColumnCount(version1, "MsgHatchInbox", "ClaimCount"), TestDatabases.ColumnCount(version1, "MsgHatchOutbox", "ClaimCount"));
        Assert.Equal((round, (Failure?)null, (Failure?)null, ("1", "1")), (round, claims[0].Failure, claims[1].Failure, columns));
        Assert.Equal([["1"], ["2"]], versions);
    }
}
