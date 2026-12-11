using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Outbox;

/// <summary>
/// The housekeeping role of the outbox dispatch store (D551): the delete of the test data and the purge of the finished
/// messages of all tenants. Each store of the outbox implements it. A store returns a <see cref="Failure"/> for a
/// failure, and does not throw. A store never reads the clock. A caller must not await one returned
/// <see cref="ValueTask{TResult}"/> two times.
/// </summary>
public interface IOutboxHousekeepingStore
{
    /// <summary>
    /// Deletes each stored message with <see cref="MessageFlags.Test"/> of all tenants, with its publish tries.
    /// It deletes no message without the flag.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of deleted messages, or the error.</returns>
    ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct);

    /// <summary>
    /// Deletes up to <paramref name="maxCount"/> finished messages of all tenants (D128), with their publish tries. A finished message has the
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
}
