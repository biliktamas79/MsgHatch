using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Tests.Unit.Contracts;

namespace MsgHatch.Data.EFCore.Tests.Integration;

/// <summary>The tenant registry contract on SQL Server with no dialect (D391).</summary>
public sealed class EntityFrameworkTenantRegistryStoreIntegTests(SqlServerFixture server)
    : TenantRegistryStoreTestsBase<EntityFrameworkTenantRegistryStore>(
        new EntityFrameworkTenantRegistryStore(server.Database("tenants").Contexts),
        _ => new EntityFrameworkTenantRegistryStoreTestData(server.Database("tenants")))
{
    [Fact]
    public async Task SaveTenantAsync_NewEntry_WritesTheColumns()
    {
        // Arrange
        var entry = ATenantEntry(North, displayName: "North shops", description: null);

        // Act
        await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal(
            ["north", "North shops", null, "1", "2030-01-01T00:00:00.0000000Z"],
            Assert.Single(await server.Database("tenants").RowsAsync(
                "SELECT Tenant, DisplayName, Description, Revision, LastModifiedAtUtc FROM [msghatch].[TenantEntry]", Ct)));
    }
}

/// <summary>The test data of the EF Core tenant registry store. A reset deletes the rows.</summary>
public sealed class EntityFrameworkTenantRegistryStoreTestData(TestDatabase database) : ITenantRegistryStoreTestData
{
    public ValueTask ResetAsync(CancellationToken ct) => database.ResetAsync(ct);
}
