using MsgHatch.Data.EFCore.MySql.Tests.Integration.TestTypes;
using MsgHatch.Data.EFCore.Tests.Integration.MySql;
using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Tests.Unit.Contracts;

namespace MsgHatch.Data.EFCore.MySql.Tests.Integration;

/// <summary>The tenant registry contract on MySQL with the dialect, on a database of the migrations of the package (D391).</summary>
public sealed class EntityFrameworkTenantRegistryStoreIntegTests(MySqlFixture server)
    : TenantRegistryStoreTestsBase<EntityFrameworkTenantRegistryStore>(
        new EntityFrameworkTenantRegistryStore(MigratedStores.ContextsOf(MigratedStores.Of(server, "tenants"))),
        _ => new MySqlTenantRegistryStoreTestData(MigratedStores.Of(server, "tenants")));
