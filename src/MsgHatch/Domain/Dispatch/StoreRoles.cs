using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The type test of the roles of a dispatch store (D551). The setup tests the instance of a factory before its wrappers,
/// because each wrapper implements each role of its side. A missing role throws at the first resolve of the store (D397).
/// </summary>
internal static class StoreRoles
{
    public static IOutboxDispatchStore RequireEachOutboxRole(IOutboxDispatchStore store) =>
        Required(store, "outbox", "IOutboxHousekeepingStore, IChannelStateStore, and IStoreHealthCheck",
        [
            (store is IOutboxHousekeepingStore, nameof(IOutboxHousekeepingStore)),
            (store is IChannelStateStore, nameof(IChannelStateStore)),
            (store is IStoreHealthCheck, nameof(IStoreHealthCheck)),
        ]);

    public static IInboxDispatchStore RequireEachInboxRole(IInboxDispatchStore store) =>
        Required(store, "inbox", "IInboxHousekeepingStore and IStoreHealthCheck",
        [
            (store is IInboxHousekeepingStore, nameof(IInboxHousekeepingStore)),
            (store is IStoreHealthCheck, nameof(IStoreHealthCheck)),
        ]);

    private static TStore Required<TStore>(TStore store, string side, string allRoles, (bool Has, string Name)[] roles)
        where TStore : class
    {
        string[] missing = [.. roles.Where(static role => !role.Has).Select(static role => role.Name)];
        return missing.Length == 0
            ? store
            : throw new InvalidOperationException(
                $"The {side} dispatch store {store.GetType().FullName} must also implement {allRoles}. It does not implement {ListOf(missing)}.");
    }

    private static string ListOf(string[] names) => names.Length switch
    {
        1 => names[0],
        2 => $"{names[0]} and {names[1]}",
        _ => $"{string.Join(", ", names[..^1])}, and {names[^1]}",
    };
}
