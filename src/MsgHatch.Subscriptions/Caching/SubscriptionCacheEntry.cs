namespace MsgHatch.Subscriptions.Caching;

/// <summary>One entry of <see cref="ISubscriptionCacheBackend.SetManyAsync"/>: the subscriptions of one key (D553).</summary>
/// <param name="Key">The key.</param>
/// <param name="Subscriptions">The subscriptions, also an empty list. Nobody changes the list after the call.</param>
/// <param name="Tags">The tags, which <see cref="ISubscriptionCacheBackend.RemoveByTagAsync"/> uses.</param>
[Equatable]
public readonly partial record struct SubscriptionCacheEntry(
    string Key, [property: SequenceEquality] IReadOnlyList<Subscription> Subscriptions, [property: SequenceEquality] IReadOnlyList<string> Tags);
