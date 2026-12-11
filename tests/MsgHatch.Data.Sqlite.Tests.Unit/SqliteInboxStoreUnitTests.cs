using Microsoft.Data.Sqlite;
using MsgHatch.Data.Sqlite.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Data.Sqlite.Tests.Unit;

public sealed class SqliteInboxStoreUnitTests()
    : InboxStoreTestsBase<SqliteInboxStore>(
        StoreRoles.OfInbox(new SqliteInboxStore(TestDatabases.NewOptions().ConnectionString, new MsgHatchJson(TestContentTypes.ARegistry()))),
        static (store, key) => store.For(key),
        static store => new SqliteInboxStoreTestData(store))
{
    public static TheoryData<string, Func<IInboxStore, CancellationToken, Task>> NullArgumentRows => new()
    {
        { "query", static (store, ct) => store.QueryAsync(null!, ct).AsTask() },
        { "query", static (store, ct) => store.CountAsync(null!, ct).AsTask() },
        { "ids", static (store, ct) => store.RetryAsync(null!, TestHost.Start.UtcDateTime, 0, ct).AsTask() },
        { "ids", static (store, ct) => store.CancelAsync(null!, TestHost.Start.UtcDateTime, ct).AsTask() },
    };

    [Theory]
    [MemberData(nameof(NullArgumentRows))]
    public async Task TenantStoreMethod_NullArgument_ThrowsArgumentNullExceptionBeforeTheDatabase_D385(
        string parameter, Func<IInboxStore, CancellationToken, Task> call)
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
        TestDatabases.Execute(Store.ConnectionString, "DROP TABLE MsgHatchInbox");

        // Act
        var error = await Store.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task AddAsync_CancelledToken_ReturnsOperationCancelledAndWritesNothing()
    {
        // Arrange
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancelled.CancelAsync();

        // Act
        var error = await TenantStore(T1).AddAsync(AMessage(T1), cancelled.Token);

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled, error?.Type);
        Assert.Empty(await TestData.GetStoredAsync(Ct));
    }

    [Fact]
    public async Task AddAsync_SameIdWithNoTenantAndATenant_WritesTwoNumberedRowsWithTheTenantTheTimeTheStatusAsTextAndTheFlagsAsAnInteger_D375()
    {
        // Arrange
        var ofNoTenant = await AddAsync(AMessage(TenantKey.None));
        var ofT1 = AMessage(T1, id: ofNoTenant.Delivery.Id, flags: MessageFlags.Test);
        var id = ofNoTenant.Delivery.Id.ToString("D");

        // Act
        await TenantStore(T1).AddAsync(ofT1, Ct);

        // Assert
        Assert.Equal(
            [
                ["1", "", id, "Pending", "2030-01-01T00:00:00.0000000Z", "0", "integer"],
                ["2", "t1", id, "Pending", "2030-01-01T00:00:00.0000000Z", "1", "integer"],
            ],
            TestDatabases.Rows(Store.ConnectionString, "SELECT Sequence, TenantId, Id, Status, NextTryAtUtc, Flags, typeof(Flags) FROM MsgHatchInbox ORDER BY Sequence"));
    }

    [Fact]
    public async Task ClaimDueAsync_RowWithAnEventThatIsNotJson_FailsTheRowAndClaimsTheOtherMessage()
    {
        // Arrange
        var unreadable = await AddAsync(AMessage(T1));
        var message = await AddAsync(AMessage(T1));
        TestDatabases.Execute(Store.ConnectionString, $"UPDATE MsgHatchInbox SET Content = '{{ not json' WHERE Id = '{unreadable.Delivery.Id:D}'");

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
        Assert.Equal(
            ["Failed", "SerializationFailed", null],
            Assert.Single(TestDatabases.Rows(
                Store.ConnectionString,
                $"SELECT Status, substr(LastError, 1, instr(LastError, ':') - 1), LeaseUntilUtc FROM MsgHatchInbox WHERE Id = '{unreadable.Delivery.Id:D}'")));
    }

    [Fact]
    public async Task ClaimDueAsync_RowWithAnEventThatIsNotJsonWithAMarker_StoresOnlyTheTypeAsLastError_D529()
    {
        // Arrange
        var unreadable = await AddAsync(AMessage(T1));
        TestDatabases.Execute(
            Store.ConnectionString, $"UPDATE MsgHatchInbox SET Content = 'nmarker-7f3a' WHERE Id = '{unreadable.Delivery.Id:D}'"); // the event is no JSON literal

        // Act
        await ClaimAsync();

        // Assert
        var lastError = Assert.Single(Assert.Single(TestDatabases.Rows(
            Store.ConnectionString, $"SELECT LastError FROM MsgHatchInbox WHERE Id = '{unreadable.Delivery.Id:D}'")));
        Assert.Equal("SerializationFailed: JsonException", lastError); // the store puts the content into its document as a JSON string, so the error has no position in the stored value
    }

    [Fact]
    public async Task AddAsync_SchemaVersionThatIsNewerThanTheCode_ReturnsUnsupportedVersionAndCreatesNoTable_D376()
    {
        // Arrange
        TestDatabases.Execute(Store.ConnectionString, "CREATE TABLE MsgHatchSchema (Version INTEGER); INSERT INTO MsgHatchSchema (Version) VALUES (2), (3);"); // the version 3 is newer than the code

        // Act
        var error = await TenantStore(T1).AddAsync(AMessage(T1), Ct);

        // Assert
        Assert.Equal(
            (FailureTypes.UnsupportedVersion, false),
            (error?.Type, TestDatabases.Rows(Store.ConnectionString, "SELECT name FROM sqlite_master WHERE name = 'MsgHatchInbox'").Count > 0));
    }

    [Fact]
    public async Task AddAsync_SchemaVersionThatIsNewerThanTheCode_KeepsTheTextOfTheInvalidDataException_D490()
    {
        // Arrange
        TestDatabases.Execute(Store.ConnectionString, "CREATE TABLE MsgHatchSchema (Version INTEGER); INSERT INTO MsgHatchSchema (Version) VALUES (2), (3);"); // the version 3 is newer than the code

        // Act
        var error = await TenantStore(T1).AddAsync(AMessage(T1), Ct);

        // Assert
        var exception = Assert.IsType<InvalidDataException>(error?.Exception);
        Assert.Equal(exception.Message, error?.Message);
    }

    [Fact]
    public async Task AddAsync_InsertThatATriggerRefusesWithAMarker_GivesTheTypeNameAndTheErrorCodeAsTheMessage_D490()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        TestDatabases.Execute(
            Store.ConnectionString, "CREATE TRIGGER RefuseInboxInserts BEFORE INSERT ON MsgHatchInbox BEGIN SELECT RAISE(ABORT, 'marker-7f3a'); END");

        // Act
        var error = await TenantStore(T1).AddAsync(AMessage(T1), Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, "SqliteException (19)", true), (error?.Type, error?.Message, error?.Exception is SqliteException));
    }

    [Fact]
    public async Task AddAsync_DatabaseInAFolderThatDoesNotExist_ReturnsUnavailable()
    {
        // Arrange
        var missing = Path.Combine(Path.GetTempPath(), "msghatch-tests", Guid.NewGuid().ToString("N"), "msghatch.db");
        var store = new SqliteInboxStore(
            new SqliteConnectionStringBuilder(Store.ConnectionString) { DataSource = missing }.ToString(), new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var error = await store.For(T1).AddAsync(AMessage(T1), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task AddAsync_MessageOfAnUnregisteredType_ReturnsSerializationFailedAndAddsNothing()
    {
        // Arrange
        var message = AMessage(T1) with { Type = new MessageType("Unknown") };

        // Act
        var error = await TenantStore(T1).AddAsync(message, Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, error?.Type);
        Assert.Empty(await TestData.GetStoredAsync(Ct));
    }

    [Fact]
    public async Task ClaimDueAsync_NewStoreInstanceOnTheSameStorage_GivesTheClaimCount2()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await ClaimAsync(); // the first instance claims, and ends with no record and no release, as a process that stops
        Time.Advance(TimeSpan.FromSeconds(31));
        var second = new SqliteInboxStore(Store.ConnectionString, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var claimed = await second.ClaimDueAsync(10, Now, TimeSpan.FromSeconds(30), Ct);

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
        TestDatabases.CopyRows(Store.ConnectionString, version1, "MsgHatchInbox", TestDatabases.InboxColumnsOfVersion1);
        var store = new SqliteInboxStore(version1, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var claimed = await store.ClaimDueAsync(10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        var versions = TestDatabases.Rows(version1, "SELECT Version FROM MsgHatchSchema ORDER BY Version");
        var delivery = Assert.Single(claimed.Value.Messages).Delivery;
        Assert.Equal([["1"], ["2"]], versions);
        Assert.Equal((message.Delivery.Id, 1), (delivery.Id, delivery.ClaimCount));
    }
}
