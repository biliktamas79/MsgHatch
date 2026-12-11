using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Outbox;

/// <summary>
/// The dispatch store of the outbox (D127): one service for all tenants. This is the dispatch role (D551): it claims the
/// due messages, records the tries, and releases the claimed messages that did not start. Each store of the outbox also
/// implements <see cref="IOutboxHousekeepingStore"/>, <see cref="IChannelStateStore"/>, and
/// <see cref="IStoreHealthCheck"/>. A store returns a <see cref="Failure"/> for a failure, and does not throw. A store
/// never reads the clock. A caller must not await one returned <see cref="ValueTask{TResult}"/> two times.
/// </summary>
public interface IOutboxDispatchStore
{
    /// <summary>
    /// Claims the pending messages of one channel with <c>NextTryAtUtc</c> at or before <paramref name="nowUtc"/>, of all
    /// tenants, and sets their <c>NextTryAtUtc</c> and <c>LeaseUntilUtc</c> to <paramref name="nowUtc"/> plus
    /// <paramref name="lease"/> (D103, D104). The claim is atomic between concurrent dispatchers. A channel with a down
    /// state claims nothing, and the result has that state. In the same atomic operation, the claim adds 1 to the
    /// <c>ClaimCount</c> of each message that it claims, and gives the message with the new count (D515). A store that
    /// does not add 1 gives its messages no claim limit (D514).
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="maxCount">The maximum number of messages. A value less than 1 gives <see cref="FailureTypes.ValidationFailed"/>.</param>
    /// <param name="nowUtc">The current time.</param>
    /// <param name="lease">The duration of the lease.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The claimed messages as their closed types, with their tenants, or the error.</returns>
    ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync(
        ChannelId channel, int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct);

    /// <summary>
    /// Adds the publish try to the stored message, and sets its delivery state in one atomic operation: the try count,
    /// the last try time, the last error, the status, and the end of the lease. It changes nothing when the stored
    /// <c>TryCount</c> is not the try number minus 1, so a repeated call never records a try two times.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="publishTry">The try.</param>
    /// <param name="nextTryAtUtc">The next try time of a transient error, or null.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null for a success, else the error.</returns>
    ValueTask<Failure?> RecordTryAsync(OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct);

    /// <summary>
    /// Releases each given message that its claim still has, and whose send did not start (D457, D516): when the stored
    /// lease end equals the lease end of the given message, the check of D373, the store sets its <c>NextTryAtUtc</c> to
    /// <paramref name="nowUtc"/> and its <c>LeaseUntilUtc</c> to null, and subtracts 1 from its <c>ClaimCount</c> (D515),
    /// in one atomic operation. It adds no publish try, and keeps the try count, the last try time, the last error, and the
    /// status. A message with no lease end, a message with another lease end, and a message that is not stored change
    /// nothing, and give no error.
    /// </summary>
    /// <param name="messages">The messages, as the claim gave them. An empty list gives 0, and calls no storage.</param>
    /// <param name="nowUtc">The current time, the new due time of each released message.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of the released messages, or the error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="messages"/> is null.</exception>
    ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct);
}
