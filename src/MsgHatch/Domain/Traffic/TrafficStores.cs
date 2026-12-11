using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The traffic wrappers of the dispatch stores (D343). The setup of each dispatch store calls it when it resolves the store,
/// so the order of <c>UseTrafficMonitoring</c> and of the setup of the stores does not matter.
/// </summary>
internal static class TrafficStores
{
    public static IInboxDispatchStore Wrap(IServiceProvider services, IInboxDispatchStore store) =>
        services.GetService<TrafficCounter>() is { } counter ? new TrafficInboxDispatchStore(store, counter) : store;

    public static IOutboxDispatchStore Wrap(IServiceProvider services, IOutboxDispatchStore store) =>
        services.GetService<TrafficCounter>() is { } counter ? new TrafficOutboxDispatchStore(store, counter) : store;
}
