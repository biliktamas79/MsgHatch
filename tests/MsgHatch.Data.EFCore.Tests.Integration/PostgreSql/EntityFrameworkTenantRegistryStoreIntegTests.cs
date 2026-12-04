using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Tests.Unit.Contracts;

namespace MsgHatch.Data.EFCore.Tests.Integration.PostgreSql;

/// <summary>The tenant registry contract on PostgreSQL with no dialect (D391).</summary>
public sealed class EntityFrameworkTenantRegistryStoreIntegTests(PostgreSqlFixture server)
    : TenantRegistryStoreTestsBase<EntityFrameworkTenantRegistryStore>(
        new EntityFrameworkTenantRegistryStore(server.Database("tenants").Contexts),
        _ => new PostgreSqlTenantRegistryStoreTestData(server.Database("tenants")));

/// <summary>The test data of the EF Core tenant registry store on PostgreSQL. A reset deletes the rows.</summary>
public sealed class PostgreSqlTenantRegistryStoreTestData(PostgreSqlTestDatabase database) : ITenantRegistryStoreTestData
{
    public ValueTask ResetAsync(CancellationToken ct) => database.ResetAsync(ct);
}
