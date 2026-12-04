using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Tests.Unit.Contracts;

namespace MsgHatch.Data.EFCore.Tests.Integration.MySql;

/// <summary>The tenant registry contract on MySQL with no dialect (D391).</summary>
public sealed class EntityFrameworkTenantRegistryStoreIntegTests(MySqlFixture server)
    : TenantRegistryStoreTestsBase<EntityFrameworkTenantRegistryStore>(
        new EntityFrameworkTenantRegistryStore(server.Database("tenants").Contexts),
        _ => new MySqlTenantRegistryStoreTestData(server.Database("tenants")));

/// <summary>The test data of the EF Core tenant registry store on MySQL. A reset empties the tables (<see cref="MySqlTestDatabase.ResetAsync"/>).</summary>
public sealed class MySqlTenantRegistryStoreTestData(MySqlTestDatabase database) : ITenantRegistryStoreTestData
{
    public ValueTask ResetAsync(CancellationToken ct) => database.ResetAsync(ct);
}
