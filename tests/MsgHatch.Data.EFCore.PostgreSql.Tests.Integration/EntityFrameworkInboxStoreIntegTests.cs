using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Data.EFCore.PostgreSql.Tests.Integration.TestTypes;
using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Data.EFCore.PostgreSql.Tests.Integration;

/// <summary>The inbox contract on PostgreSQL with the dialect, on a database of the migrations of the package (D318, D320).</summary>
public sealed class EntityFrameworkInboxStoreIntegTests(PostgreSqlFixture server)
    : InboxStoreTestsBase<EntityFrameworkInboxStore>(
        StoreRoles.OfInbox(new EntityFrameworkInboxStore(MigratedStores.ContextsOf(MigratedStores.Of(server, "inbox")), new MsgHatchJson(TestContentTypes.ARegistry()))),
        static (store, key) => store.For(key),
        _ => new PostgreSqlInboxStoreTestData(MigratedStores.Of(server, "inbox")))
{
    [Fact]
    public async Task ClaimDueAsync_DueMessage_ClaimsItWithTheSkipLockedStatementOfTheDialect()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
        Assert.Contains(
            MigratedStores.ServicesOf(MigratedStores.Of(server, "inbox")).LogRecords(),
            static record => record.Message.Contains("FOR UPDATE SKIP LOCKED", StringComparison.Ordinal));
    }

    [Fact]
    public async Task QueryAsync_DueTimeWithAPartOfAMicrosecond_GivesTheDueTimeCutDownToTheMicrosecond()
    {
        // Arrange
        await AddAsync(AMessage(T1, nextTryAtUtc: Now.AddTicks(19)));

        // Act
        var page = await TenantStore(T1).QueryAsync(new InboxQuery {  }, Ct);

        // Assert
        Assert.Equal(Now.AddTicks(10), Assert.Single(page.Value.Items).Delivery.NextTryAtUtc);
    }

    [Fact]
    public async Task PurgeAsync_10000FinishedRows_ReadsEachRangeThroughThePurgeIndex()
    {
        // Arrange
        var database = MigratedStores.Of(server, "inbox");
        await using var host = MigratedStores.Build(database.ConnectionString);
        var store = new EntityFrameworkInboxStore(host.GetRequiredService<IDbContextFactory<MsgHatchDbContext>>(), new MsgHatchJson(TestContentTypes.ARegistry()));
        await PurgePlans.AddInParallelAsync(
            PurgePlans.FinishedDeliveries(10_000, Now), async (delivery, ct) => await TenantStore(T1).AddAsync(AMessage(T1) with { Delivery = delivery }, ct), Ct);
        await database.ExecuteAsync("ANALYZE msghatch.\"Inbox\"", Ct);
        await store.PurgeAsync(Now.AddDays(-30), maxCount: 10_000, Ct); // a limit before each row, so each of the 6 ranges logs its statement and deletes nothing

        // Act
        var plans = await PurgePlans.PlansOfAsync(
            PurgePlans.DeleteStatementsOf(host), statement => PurgePlans.PostgreSqlPlanAsync(database.ConnectionString, statement, Now, Ct));

        // Assert
        Assert.Equal(
            Enumerable.Repeat("through the index", 6),
            plans.Select(static plan => PurgePlans.RuleOf(plan, "Index Scan IX_Inbox_Purge", "Sort", "Incremental Sort", "Seq Scan", "Bitmap")));
    }
}
