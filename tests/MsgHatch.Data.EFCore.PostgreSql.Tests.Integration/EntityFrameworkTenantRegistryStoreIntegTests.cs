using MsgHatch.Data.EFCore.PostgreSql.Tests.Integration.TestTypes;
using MsgHatch.Data.EFCore.Tests.Integration.PostgreSql;
using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Tests.Unit.Contracts;

namespace MsgHatch.Data.EFCore.PostgreSql.Tests.Integration;

/// <summary>The tenant registry contract on PostgreSQL with the dialect, on a database of the migrations of the package (D391).</summary>
public sealed class EntityFrameworkTenantRegistryStoreIntegTests(PostgreSqlFixture server)
    : TenantRegistryStoreTestsBase<EntityFrameworkTenantRegistryStore>(
        new EntityFrameworkTenantRegistryStore(MigratedStores.ContextsOf(MigratedStores.Of(server, "tenants"))),
        _ => new PostgreSqlTenantRegistryStoreTestData(MigratedStores.Of(server, "tenants")));
