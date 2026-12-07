using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Data.EFCore.SqlServer.Tests.Integration.TestTypes;
using MsgHatch.Subscriptions.Tests.Unit.Contracts;

namespace MsgHatch.Subscriptions.Data.EFCore.SqlServer.Tests.Integration;

/// <summary>The parallel writes of the EF Core subscription store on SqlServer with the dialect, on a database of the migrations of the package (D385, D523).</summary>
public sealed class EntityFrameworkSubscriptionStoreParallelWritesIntegTests(SqlServerFixture server)
    : ParallelSubscriptionWritesTestsBase<EntityFrameworkSubscriptionStore>(
        MigratedSubscriptionStores.StoreOf(MigratedSubscriptionStores.Of(server, "parallel"), TenantKey.None),
        new MigratedSubscriptionStores.TestData(MigratedSubscriptionStores.Of(server, "parallel")));
