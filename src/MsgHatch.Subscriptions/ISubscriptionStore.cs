using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions;

/// <summary>
/// The store of the subscriptions of all three levels of one tenant (D78, D116). It is a tenant service: the store of a
/// key holds only the subscriptions of its tenant. Each method returns an error for a failure and does not throw. A caller
/// must not await one <see cref="ValueTask"/> two times.
/// </summary>
public interface ISubscriptionStore
{
    /// <summary>
    /// Gives, for one message type, the default subscriptions, the subscriptions of the given companies, and the
    /// subscriptions of the given users, in one call. It does no resolution.
    /// </summary>
    /// <param name="type">The message type.</param>
    /// <param name="companies">The companies.</param>
    /// <param name="users">The users.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The subscriptions, or an error.</returns>
    ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct);

    /// <summary>
    /// Gives one page of the subscriptions that match all given filters, in the order of the id as the text of the format
    /// D, compared ordinal, after the cursor of the query (D377). A null filter matches each value.
    /// <see cref="SubscriptionPage.Of"/> makes the page for a store that reads the subscriptions into memory.
    /// </summary>
    /// <param name="query">The filters and the page. The caller checked the limit.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The page, or an error.</returns>
    ValueTask<FailureOr<SubscriptionPage>> QueryAsync(SubscriptionQuery query, CancellationToken ct);

    /// <summary>
    /// Gives the number of the subscriptions that match all given filters, for each message type and owner level (D377).
    /// It ignores the limit and the cursor of the query.
    /// </summary>
    /// <param name="query">The filters.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>One count for each message type and owner level with a subscription, in no given order, or an error.</returns>
    ValueTask<FailureOr<IReadOnlyList<SubscriptionCount>>> CountAsync(SubscriptionQuery query, CancellationToken ct);

    /// <summary>Gives one subscription, or null for an unknown id.</summary>
    /// <param name="id">The id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The subscription, null, or an error.</returns>
    ValueTask<FailureOr<Subscription?>> GetAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Adds a subscription. A second subscription with the same owner, message type, channel, and recipient kind gives
    /// <see cref="FailureTypes.Conflict"/> (rule 2.4.1 of the subscription domain). So do an opt-out for all channels when the owner
    /// has a subscription for the scope users of the message type, and a subscription for the scope users when the owner has
    /// an opt-out for all channels of the message type (rules 2.4.2 and 2.4.3). The store checks the rules in the same lock or
    /// transaction as the write, so two parallel changes cannot break them (D385).
    /// </summary>
    /// <param name="subscription">The subscription.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, or an error.</returns>
    ValueTask<Failure?> AddAsync(Subscription subscription, CancellationToken ct);

    /// <summary>
    /// Replaces a subscription. A stored revision that is not <paramref name="expectedRevision"/> gives
    /// <see cref="FailureTypes.Conflict"/>, and an unknown id gives <see cref="FailureTypes.NotFound"/>. The rules 2.4.1 to 2.4.3 of
    /// <see cref="AddAsync"/> also give <see cref="FailureTypes.Conflict"/> (D385).
    /// </summary>
    /// <param name="subscription">The new state of the subscription.</param>
    /// <param name="expectedRevision">The revision that the store must have.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, or an error.</returns>
    ValueTask<Failure?> UpdateAsync(Subscription subscription, int expectedRevision, CancellationToken ct);

    /// <summary>Deletes a subscription. An unknown id succeeds.</summary>
    /// <param name="id">The id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, or an error.</returns>
    ValueTask<Failure?> DeleteAsync(Guid id, CancellationToken ct);
}
