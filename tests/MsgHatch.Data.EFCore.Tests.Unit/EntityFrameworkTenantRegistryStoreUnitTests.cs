using MsgHatch.Data.EFCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Data.EFCore.Tests.Unit;

/// <summary>The tenant registry contract on the EF Core SQLite provider (D391).</summary>
public sealed class EntityFrameworkTenantRegistryStoreUnitTests : TenantRegistryStoreTestsBase<EntityFrameworkTenantRegistryStore>
{
    private readonly SqliteTestDatabase _database;

    public EntityFrameworkTenantRegistryStoreUnitTests()
        : this(new SqliteTestDatabase())
    {
    }

    private EntityFrameworkTenantRegistryStoreUnitTests(SqliteTestDatabase database)
        : base(new EntityFrameworkTenantRegistryStore(database.Contexts), _ => new EntityFrameworkTenantRegistryStoreTestData(database))
    {
        _database = database;
    }

    [Fact]
    public async Task GetTenantsAsync_RowWithAnEmptyTenantId_GivesSerializationFailed()
    {
        // Arrange
        _database.Execute("INSERT INTO TenantEntry VALUES ('', NULL, NULL, 1, '2030-01-01 00:00:00')"); // an empty tenant id

        // Act
        var tenants = await Store.GetTenantsAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, tenants.Failure?.Type);
    }

    [Fact]
    public async Task SaveTenantAsync_TableThatDoesNotExist_GivesUnavailable()
    {
        // Arrange
        _database.Execute("DROP TABLE TenantEntry");

        // Act
        var error = await Store.SaveTenantAsync(ATenantEntry(), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }
}

/// <summary>
/// The test data of the EF Core tenant registry store on SQLite. A reset makes a new file with the tables. The disposal
/// deletes the file.
/// </summary>
public sealed class EntityFrameworkTenantRegistryStoreTestData(SqliteTestDatabase database) : ITenantRegistryStoreTestData, IAsyncDisposable
{
    public ValueTask ResetAsync(CancellationToken ct) => database.ResetAsync(database.Contexts, ct);

    public ValueTask DisposeAsync()
    {
        database.Dispose();
        return ValueTask.CompletedTask;
    }
}
