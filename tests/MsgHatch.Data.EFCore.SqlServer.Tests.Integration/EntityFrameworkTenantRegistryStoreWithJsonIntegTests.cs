using MsgHatch.Data.EFCore.SqlServer.Tests.Integration.TestTypes;
using MsgHatch.Data.EFCore.Tests.Integration;
using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Tests.Unit.Contracts;

namespace MsgHatch.Data.EFCore.SqlServer.Tests.Integration;

/// <summary>
/// The tenant registry contract on SQL Server with the option <c>JsonColumnType = "json"</c>, on a database of the
/// migrations of the package (D323, D391).
/// </summary>
public sealed class EntityFrameworkTenantRegistryStoreWithJsonIntegTests(SqlServerFixture server)
    : TenantRegistryStoreTestsBase<EntityFrameworkTenantRegistryStore>(
        new EntityFrameworkTenantRegistryStore(
            MigratedStores.ContextsOf(MigratedStores.Of(server, "tenants_json", MigratedStores.WithJson), MigratedStores.WithJson)),
        _ => new EntityFrameworkTenantRegistryStoreTestData(MigratedStores.Of(server, "tenants_json", MigratedStores.WithJson)));
