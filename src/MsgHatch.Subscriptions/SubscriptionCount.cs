using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions;

/// <summary>The number of the stored subscriptions of one message type and one owner level (D377).</summary>
/// <param name="Type">The message type.</param>
/// <param name="Level">The level of the owner.</param>
/// <param name="Count">The number of subscriptions, at least 1.</param>
public sealed record SubscriptionCount(MessageType Type, SubscriptionLevel Level, int Count)
{
    /// <summary>Counts the subscriptions for each message type and owner level, for a store that reads them into memory.</summary>
    /// <param name="subscriptions">The subscriptions that match the filters of a query.</param>
    /// <returns>One count for each message type and owner level with a subscription, in no given order.</returns>
    public static IReadOnlyList<SubscriptionCount> Of(IEnumerable<Subscription> subscriptions) =>
    [
        .. subscriptions
            .GroupBy(static subscription => (subscription.Type, subscription.Owner.Level))
            .Select(static group => new SubscriptionCount(group.Key.Type, group.Key.Level, group.Count())),
    ];
}
