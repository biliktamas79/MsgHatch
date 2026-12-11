using MsgHatch.Data.Sqlite.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Data.Sqlite.Tests.Unit;

public sealed class SqliteTenantRegistryStoreUnitTests()
    : TenantRegistryStoreTestsBase<SqliteTenantRegistryStore>(
        new SqliteTenantRegistryStore(TestDatabases.NewOptions().ConnectionString),
        static store => new SqliteTenantRegistryStoreTestData(store))
{
    [Fact]
    public async Task SaveTenantAsync_NewEntry_WritesTheColumnsAsTextAndIntegers_D391()
    {
        // Arrange
        var entry = ATenantEntry(North, displayName: "North shops", description: null);

        // Act
        await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal(
            ["north", "North shops", null, "1", "2030-01-01T00:00:00.0000000Z"],
            Assert.Single(TestDatabases.Rows(
                Store.ConnectionString, "SELECT Tenant, DisplayName, Description, CAST(Revision AS TEXT), LastModifiedAtUtc FROM MsgHatchTenantEntry")));
    }

    [Fact]
    public async Task GetTenantAsync_CancelledToken_ReturnsOperationCancelled()
    {
        // Arrange
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancelled.CancelAsync();

        // Act
        var entry = await Store.GetTenantAsync(North, cancelled.Token);

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled, entry.Failure?.Type);
    }
}

/// <summary>The test data of the SQLite tenant registry store. A reset deletes the database file.</summary>
public sealed class SqliteTenantRegistryStoreTestData(SqliteTenantRegistryStore store) : ITenantRegistryStoreTestData
{
    public ValueTask ResetAsync(CancellationToken ct)
    {
        TestDatabases.Delete(store.ConnectionString);
        return ValueTask.CompletedTask;
    }
}
