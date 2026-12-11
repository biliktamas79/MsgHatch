using System.Diagnostics.CodeAnalysis;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Inbox;

/// <summary>
/// The dispatch store of the inbox (D127): one service for all tenants. It claims the due messages, and records the
/// result of each processing. A store returns a <see cref="Failure"/> for a failure, and does not throw. A store never
/// reads the clock. A caller must not await one returned <see cref="ValueTask{TResult}"/> two times.
/// </summary>
public interface IInboxDispatchStore
{
    /// <summary>
    /// Claims the pending messages with <c>NextTryAtUtc</c> at or before <paramref name="nowUtc"/>, of all tenants, and
    /// sets their <c>NextTryAtUtc</c> and <c>LeaseUntilUtc</c> to <paramref name="nowUtc"/> plus <paramref name="lease"/>
    /// (D103). The claim is atomic between concurrent processors. In the same atomic operation, the claim adds 1 to the
    /// <c>ClaimCount</c> of each message that it claims, and gives the message with the new count (D515). A store that
    /// does not add 1 gives its messages no claim limit (D514).
    /// </summary>
    /// <param name="maxCount">The maximum number of messages. A value less than 1 gives <see cref="FailureTypes.ValidationFailed"/>.</param>
    /// <param name="nowUtc">The current time.</param>
    /// <param name="lease">The duration of the lease.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The claimed messages as their closed types, with their tenants, or the error.</returns>
    ValueTask<FailureOr<ClaimResult<ReceivedMessage>>> ClaimDueAsync(int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct);

    /// <summary>
    /// Marks the stored message as processed: it adds 1 to the try count, sets the last try time, and ends the lease. It
    /// changes the message only when its stored lease end equals the lease end of <paramref name="message"/> (D373).
    /// </summary>
    /// <param name="message">The message, as the claim gave it.</param>
    /// <param name="triedAtUtc">The time of the processing.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// Null for a success, <see cref="FailureTypes.Conflict"/> when another claim has the message, or else the error.
    /// </returns>
    ValueTask<Failure?> CompleteAsync(ReceivedMessage message, DateTime triedAtUtc, CancellationToken ct);

    /// <summary>
    /// Records a failed processing: it adds 1 to the try count, sets the last try time and the last error, and ends the
    /// lease. With a next try time, the message stays pending until that time. With no next try time, it fails permanently.
    /// It changes the message only when its stored lease end equals the lease end of <paramref name="message"/> (D373).
    /// </summary>
    /// <param name="message">The message, as the claim gave it.</param>
    /// <param name="error">The text of the error.</param>
    /// <param name="triedAtUtc">The time of the processing.</param>
    /// <param name="nextTryAtUtc">The next try time, or null for a permanent failure.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// Null for a success, <see cref="FailureTypes.Conflict"/> when another claim has the message, or else the error.
    /// </returns>
    [SuppressMessage("Naming", "CA1716", Justification = "Section 4.6 of the design fixes the parameter name error.")]
    ValueTask<Failure?> FailAsync(
        ReceivedMessage message, string error, DateTime triedAtUtc, DateTime? nextTryAtUtc, CancellationToken ct);

    /// <summary>
    /// Releases each given message that its claim still has, and whose pipeline did not start (D457, D516): when the
    /// stored lease end equals the lease end of the given message, the check of D373, the store sets its
    /// <c>NextTryAtUtc</c> to <paramref name="nowUtc"/> and its <c>LeaseUntilUtc</c> to null, and subtracts 1 from its
    /// <c>ClaimCount</c> (D515), in one atomic operation. It adds no try, and keeps the try count, the last try time, the
    /// last error, and the status. A message with no lease end, a message with another lease end, and a message that is
    /// not stored change nothing, and give no error.
    /// </summary>
    /// <param name="messages">The messages, as the claim gave them. An empty list gives 0, and calls no storage.</param>
    /// <param name="nowUtc">The current time, the new due time of each released message.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of the released messages, or the error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="messages"/> is null.</exception>
    ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct);

    /// <summary>Deletes each stored message with <see cref="MessageFlags.Test"/> of all tenants. It deletes no message without the flag.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of deleted messages, or the error.</returns>
    ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct);

    /// <summary>
    /// Deletes up to <paramref name="maxCount"/> finished messages of all tenants (D128). A finished message has the
    /// status <see cref="DeliveryStatus.Done"/>, <see cref="DeliveryStatus.Failed"/>, or <see cref="DeliveryStatus.Cancelled"/>,
    /// and a finish time before <paramref name="finishedBeforeUtc"/>. The finish time is <c>LastTryAtUtc</c>, or
    /// <c>CreatedAtUtc</c> for a message with no try. It never deletes a pending message. A purged id is a new message
    /// when it comes again.
    /// </summary>
    /// <param name="finishedBeforeUtc">The time before which a message must finish.</param>
    /// <param name="maxCount">The maximum number of messages. A value less than 1 gives <see cref="FailureTypes.ValidationFailed"/>.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of deleted messages, or the error.</returns>
    ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct);

    /// <summary>
    /// Checks that the store answers, for the store check of the health checks (D441). The store decides how it checks
    /// itself, and the check changes no message: a file store creates, reads, and deletes a probe file, and a database store
    /// opens its connection and reads its table with a query that gives no row.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null when the store answers, else the error.</returns>
    ValueTask<Failure?> CheckHealthAsync(CancellationToken ct);
}
