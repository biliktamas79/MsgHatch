using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;

namespace MsgHatch.Tests.Unit.Contracts;

/// <summary>
/// The roles of the outbox store under test (D551), which a subclass gives to <see cref="OutboxStoreTestsBase{TStore}"/>.
/// The subclass of the tenant composite gives the roles that it resolves from the container, because the composite is internal.
/// </summary>
/// <typeparam name="TStore">The store, which implements the dispatch role.</typeparam>
public sealed record OutboxStoreRoles<TStore>(
    TStore Store, IOutboxHousekeepingStore Housekeeping, IChannelStateStore ChannelStates, IStoreHealthCheck Health)
    where TStore : class, IOutboxDispatchStore;

/// <summary>The roles of the inbox store under test (D551), which a subclass gives to <see cref="InboxStoreTestsBase{TStore}"/>.</summary>
/// <typeparam name="TStore">The store, which implements the dispatch role.</typeparam>
public sealed record InboxStoreRoles<TStore>(TStore Store, IInboxHousekeepingStore Housekeeping, IStoreHealthCheck Health)
    where TStore : class, IInboxDispatchStore;

/// <summary>The roles of one store that implements each role of its side.</summary>
public static class StoreRoles
{
    public static OutboxStoreRoles<TStore> OfOutbox<TStore>(TStore store)
        where TStore : class, IOutboxDispatchStore, IOutboxHousekeepingStore, IChannelStateStore, IStoreHealthCheck =>
        new(store, store, store, store);

    public static InboxStoreRoles<TStore> OfInbox<TStore>(TStore store)
        where TStore : class, IInboxDispatchStore, IInboxHousekeepingStore, IStoreHealthCheck =>
        new(store, store, store);
}
