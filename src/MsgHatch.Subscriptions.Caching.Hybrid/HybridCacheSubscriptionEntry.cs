using System.ComponentModel;

namespace MsgHatch.Subscriptions.Caching.Hybrid;

/// <summary>
/// One entry of <see cref="HybridCacheSubscriptionBackend"/>: the subscriptions of one message type and one owner. The
/// type is sealed and immutable, so HybridCache keeps the instance in memory, and gives it to each read with no copy
/// (D152). <c>UseHybridSubscriptionCache</c> gives HybridCache the serializer of the type, which writes the format of the
/// cached subscriptions for a distributed level (D387).
/// </summary>
/// <param name="Subscriptions">The subscriptions. Nobody changes the list after the entry exists.</param>
[ImmutableObject(true)]
[Equatable]
internal sealed partial record HybridCacheSubscriptionEntry([property: SequenceEquality] IReadOnlyList<Subscription> Subscriptions);
