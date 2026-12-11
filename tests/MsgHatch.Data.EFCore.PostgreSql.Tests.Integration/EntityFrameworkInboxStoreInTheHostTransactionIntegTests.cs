using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Data.EFCore.PostgreSql.Tests.Integration.TestTypes;
using MsgHatch.Data.EFCore.Tests.Integration.TestTypes;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using Npgsql;
using NSubstitute;

namespace MsgHatch.Data.EFCore.PostgreSql.Tests.Integration;

/// <summary>
/// The inbox contract on PostgreSQL with the inbox in the transaction of the host (D331, D332), on a database of the
/// migrations of the package: each add stages the row in a new context of the host, and the host saves it. The other tests
/// use a transaction of the host and the unique key of the server.
/// </summary>
public sealed class EntityFrameworkInboxStoreInTheHostTransactionIntegTests(PostgreSqlFixture server)
    : InboxStoreTestsBase<EntityFrameworkInboxStore>(
        StoreRoles.OfInbox(new EntityFrameworkInboxStore(MigratedStores.ContextsOf(MigratedStores.OfHost(server)), new MsgHatchJson(TestContentTypes.ARegistry()))),
        (store, key) => new HostSavingInboxStore(store, key, () => MigratedStores.HostContextOf(MigratedStores.OfHost(server))),
        _ => new PostgreSqlInboxStoreTestData(MigratedStores.OfHost(server)))
{
    private readonly PostgreSqlTestDatabase _database = MigratedStores.OfHost(server);

    [Fact]
    public async Task SaveChangesAsync_CommitOfATransactionOfTheHost_StoresTheRowOfTheHostAndTheInboxRow()
    {
        // Arrange
        await using var host = MigratedStores.HostContextOf(_database);
        var order = AnOrder();
        await using var transaction = await host.Database.BeginTransactionAsync(Ct);
        host.Orders.Add(order);
        await Store.For(T1, host).AddAsync(AMessage(T1), Ct);
        await host.SaveChangesAsync(Ct);

        // Act
        await transaction.CommitAsync(Ct);

        // Assert
        Assert.Equal([["1", "1"]], await CountsAsync(order));
    }

    [Fact]
    public async Task SaveChangesAsync_RollbackOfATransactionOfTheHost_StoresNeitherRow()
    {
        // Arrange
        await using var host = MigratedStores.HostContextOf(_database);
        var order = AnOrder();
        await using var transaction = await host.Database.BeginTransactionAsync(Ct);
        host.Orders.Add(order);
        await Store.For(T1, host).AddAsync(AMessage(T1), Ct);
        await host.SaveChangesAsync(Ct);

        // Act
        await transaction.RollbackAsync(Ct);

        // Assert
        Assert.Equal([["0", "0"]], await CountsAsync(order));
    }

    [Fact]
    public async Task SaveChangesAsync_InboxIdThatIsStored_FailsOnTheUniqueKeyOfTheServerAndStoresNoRowOfTheHost()
    {
        // Arrange
        var stored = await AddAsync(AMessage(T1));
        await using var host = MigratedStores.HostContextOf(_database);
        var order = AnOrder();
        host.Orders.Add(order);
        await Store.For(T1, host).AddAsync(AMessage(T1, id: stored.Delivery.Id), Ct);

        // Act
        var exception = await Record.ExceptionAsync(() => host.SaveChangesAsync(Ct));

        // Assert
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(Assert.IsType<DbUpdateException>(exception).InnerException).SqlState);
        Assert.Equal([["0", "1"]], await CountsAsync(order));
    }

    [Fact]
    public async Task CommitAsync_TransactionOfTheHostWithAnInboxRow_NotifiesTheInboxTopicOnlyAfterTheCommit()
    {
        // Arrange
        var signal = Substitute.For<IDispatchSignal>();
        await using var provider = MigratedStores.BuildWithHostContext(_database, signal);
        await using var scope = provider.CreateAsyncScope();
        var host = scope.ServiceProvider.GetRequiredService<TestHostContext>();
        await using var transaction = await host.Database.BeginTransactionAsync(Ct);
        await scope.ServiceProvider.GetRequiredService<IInboxStore>().AddAsync(TestMessages.AReceivedMessage(new TestEvent("text")), Ct);

        // Act: the save
        await host.SaveChangesAsync(Ct);

        // Assert: no wake before the commit
        _ = signal.DidNotReceive().NotifyAsync(Arg.Any<DispatchTopic>(), Arg.Any<CancellationToken>());

        // Act: the commit
        await transaction.CommitAsync(Ct);

        // Assert: one wake after the commit
        _ = signal.Received(1).NotifyAsync(DispatchTopic.Inbox, Ct);
    }

    private static TestOrder AnOrder() => new() { Text = $"order {Guid.NewGuid():N}", CreatedAtUtc = TestHost.Start.UtcDateTime };

    private Task<List<string?[]>> CountsAsync(TestOrder order) =>
        _database.RowsAsync(
            $"SELECT (SELECT COUNT(*) FROM \"Orders\" WHERE \"text\" = '{order.Text}'), (SELECT COUNT(*) FROM \"msghatch\".\"Inbox\")", Ct);
}
