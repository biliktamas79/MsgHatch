using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Data.EFCore.MySql.Tests.Integration.TestTypes;
using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Data.EFCore.MySql.Tests.Integration;

/// <summary>The outbox contract on MySQL with the dialect, on a database of the migrations of the package (D318, D320, D325).</summary>
public sealed class EntityFrameworkOutboxStoreIntegTests(MySqlFixture server)
    : OutboxStoreTestsBase<EntityFrameworkOutboxStore>(
        StoreRoles.OfOutbox(new EntityFrameworkOutboxStore(MigratedStores.ContextsOf(MigratedStores.Of(server, "outbox")), new MsgHatchJson(TestContentTypes.ARegistry()))),
        static (store, key) => store.For(key),
        _ => new MySqlOutboxStoreTestData(MigratedStores.Of(server, "outbox")))
{
    [Fact]
    public async Task PurgeAsync_10000FinishedRows_ReadsEachRangeThroughThePurgeIndex()
    {
        // Arrange
        var database = MigratedStores.Of(server, "outbox");
        await using var host = MigratedStores.Build(database.ConnectionString);
        var store = new EntityFrameworkOutboxStore(host.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>(), new MsgHatchJson(TestContentTypes.ARegistry()));
        OutgoingMessage<TestEnvelope>[] finished = [.. PurgePlans.FinishedDeliveries(10_000, Now).Select(delivery => AMessage(T1) with { Delivery = delivery })];
        await TenantStore(T1).AddAsync(finished, Ct);
        await database.ExecuteAsync("ANALYZE TABLE `MsgHatchOutbox`", Ct);
        await store.PurgeAsync(Now.AddDays(-30), maxCount: 10_000, Ct); // a limit before each row, so each of the 6 ranges logs its statement and deletes nothing

        // Act
        var plans = await PurgePlans.PlansOfAsync(
            PurgePlans.DeleteStatementsOf(host), statement => PurgePlans.MySqlPlanAsync(database.ConnectionString, statement, Now, Ct));

        // Assert
        Assert.Equal(
            Enumerable.Repeat("through the index", 6),
            plans.Select(static plan => PurgePlans.RuleOf(plan, "range IX_Outbox_Purge", "filesort", "ALL", "index ")));
    }
}
