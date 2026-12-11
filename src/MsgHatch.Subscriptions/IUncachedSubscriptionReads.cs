using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions;

/// <summary>
/// The read that a wrapper of a subscription store gives to the store below the caching wrapper (D559). The management
/// API uses it, so a stale entry of the cache never decides a conflict or a state. The routing reads through the cache.
/// </summary>
internal interface IUncachedSubscriptionReads
{
    /// <summary>Reads as <see cref="ISubscriptionStore.FindForDeliveryAsync"/> does, with no read of the cache.</summary>
    /// <param name="type">The message type.</param>
    /// <param name="companies">The companies.</param>
    /// <param name="users">The users.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The subscriptions, or an error.</returns>
    ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryUncachedAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct);
}
