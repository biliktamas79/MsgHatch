using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The commands of the delivery management for the repairs (section 4.19, D107, D289). It is a tenant service: its message
/// members change the tenant stores of its key. Its channel members, <see cref="DeleteTestDataAsync"/>, and
/// <see cref="PurgeAsync"/> act on all tenants, because a channel is global (D106). So only the commands of
/// <see cref="TenantKey.None"/> pause and resume a channel, delete the test data, and purge. A member returns an
/// <see cref="Failure"/> for a failure, and does not throw: <see cref="FailureTypes.ValidationFailed"/> for a request that breaks
/// <see cref="DeliveryRules"/>, and <see cref="FailureTypes.NotFound"/> for an unknown channel. A caller must not await one returned
/// <see cref="ValueTask{TResult}"/> two times.
/// </summary>
public interface IDeliveryCommands
{
    /// <summary>
    /// Pauses a channel for each publisher instance (D106): each publisher instance of the channel stops at its next
    /// claim, until a resume. Only the commands of <see cref="TenantKey.None"/> can pause.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="note">The text of the person, at most 500 characters, or null.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null for a success, else the error.</returns>
    ValueTask<Failure?> PauseChannelAsync(ChannelId channel, string? note, CancellationToken ct);

    /// <summary>
    /// Ends the down state of a channel for each reason, and notifies the topic of the channel, so that the publishers
    /// claim at once. Only the commands of <see cref="TenantKey.None"/> can resume.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null for a success, else the error.</returns>
    ValueTask<Failure?> ResumeChannelAsync(ChannelId channel, CancellationToken ct);

    /// <summary>
    /// Retries the received messages of the tenant that match the query (D111). The query needs at least one filter.
    /// The command acts on the matched messages page by page. An error of a later page keeps the changes of the pages before,
    /// so the caller repeats the command (D484).
    /// </summary>
    /// <param name="query">The filters.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The numbers of the matched and the changed messages, or the error.</returns>
    ValueTask<FailureOr<DeliveryActionResult>> RetryReceivedAsync(InboxQuery query, CancellationToken ct);

    /// <summary>
    /// Cancels the received messages of the tenant that match the query (D110). The query needs at least one filter.
    /// The command acts on the matched messages page by page. An error of a later page keeps the changes of the pages before,
    /// so the caller repeats the command (D484).
    /// </summary>
    /// <param name="query">The filters.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The numbers of the matched and the changed messages, or the error.</returns>
    ValueTask<FailureOr<DeliveryActionResult>> CancelReceivedAsync(InboxQuery query, CancellationToken ct);

    /// <summary>
    /// Retries the outgoing messages of the tenant that match the query (D111). The query needs at least one filter.
    /// The command acts on the matched messages page by page. An error of a later page keeps the changes of the pages before,
    /// so the caller repeats the command (D484).
    /// </summary>
    /// <param name="query">The filters.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The numbers of the matched and the changed messages, or the error.</returns>
    ValueTask<FailureOr<DeliveryActionResult>> RetryOutgoingAsync(OutboxQuery query, CancellationToken ct);

    /// <summary>
    /// Cancels the outgoing messages of the tenant that match the query (D110). The query needs at least one filter.
    /// The command acts on the matched messages page by page. An error of a later page keeps the changes of the pages before,
    /// so the caller repeats the command (D484).
    /// </summary>
    /// <param name="query">The filters.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The numbers of the matched and the changed messages, or the error.</returns>
    ValueTask<FailureOr<DeliveryActionResult>> CancelOutgoingAsync(OutboxQuery query, CancellationToken ct);

    /// <summary>
    /// Deletes each message with <see cref="MessageFlags.Test"/> of all tenants from the inbox and the outbox (section 4.18).
    /// Only the commands of <see cref="TenantKey.None"/> can delete the test data.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The numbers of the deleted messages, or the error.</returns>
    ValueTask<FailureOr<DeletedMessages>> DeleteTestDataAsync(CancellationToken ct);

    /// <summary>
    /// Deletes up to <paramref name="maxCount"/> finished messages of all tenants from the inbox, and up to
    /// <paramref name="maxCount"/> from the outbox (D128). Only the commands of <see cref="TenantKey.None"/> can purge.
    /// <paramref name="maxCount"/> is 1 to 10,000, so a caller that wants to delete more messages repeats the purge (D484).
    /// </summary>
    /// <param name="finishedBeforeUtc">The time before which a message must finish. It is not after the current time of the server.</param>
    /// <param name="maxCount">The maximum number of messages of each store, 1 to 10,000.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The numbers of the deleted messages, or the error.</returns>
    ValueTask<FailureOr<DeletedMessages>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct);
}
