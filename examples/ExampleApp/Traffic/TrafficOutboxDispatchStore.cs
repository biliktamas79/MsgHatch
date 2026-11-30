using System.Runtime.CompilerServices;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;

namespace ExampleApp.Traffic;

/// <summary>
/// The traffic wrapper of the outbox dispatch store (D337). Each member calls the inner store, and returns its result
/// with no change. A try counts after the inner store records it with no error, so the second call of the loop after
/// an error of the store counts the try only one time. The tries <c>Suppressed</c> and <c>Expired</c> count too, because
/// the loop records them with no call of the transport.
/// </summary>
/// <param name="inner">The outbox dispatch store of the host.</param>
/// <param name="counter">The traffic counter.</param>
public sealed class TrafficOutboxDispatchStore(IOutboxDispatchStore inner, TrafficCounter counter) : IOutboxDispatchStore
{
    /// <inheritdoc/>
    public ValueTask<ErrorOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync(
        ChannelId channel, int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        inner.ClaimDueAsync(channel, maxCount, nowUtc, lease, ct);

    /// <inheritdoc/>
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Error?> RecordTryAsync(OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(publishTry);
        var error = await inner.RecordTryAsync(message, publishTry, nextTryAtUtc, ct);
        if (error is null)
        {
            counter.AddTry(message, publishTry.Outcome);
        }

        return error;
    }

    /// <inheritdoc/>
    public ValueTask<ErrorOr<int>> DeleteTestDataAsync(CancellationToken ct) => inner.DeleteTestDataAsync(ct);

    /// <inheritdoc/>
    public ValueTask<ErrorOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) => inner.CountAsync(query, ct);

    /// <inheritdoc/>
    public ValueTask<ErrorOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) =>
        inner.PurgeAsync(finishedBeforeUtc, maxCount, ct);

    /// <inheritdoc/>
    public ValueTask<ErrorOr<IReadOnlyList<ChannelDown>>> GetDownChannelsAsync(CancellationToken ct) => inner.GetDownChannelsAsync(ct);

    /// <inheritdoc/>
    public ValueTask<ErrorOr<bool>> SetChannelDownAsync(ChannelDown down, CancellationToken ct) => inner.SetChannelDownAsync(down, ct);

    /// <inheritdoc/>
    public ValueTask<ErrorOr<bool>> SetChannelUpAsync(ChannelId channel, ChannelDownReason? reason, DateTime upAtUtc, CancellationToken ct) =>
        inner.SetChannelUpAsync(channel, reason, upAtUtc, ct);

    /// <inheritdoc/>
    public ValueTask<ErrorOr<IReadOnlyList<ChannelState>>> GetChannelStatesAsync(DateTime fromUtc, CancellationToken ct) =>
        inner.GetChannelStatesAsync(fromUtc, ct);

    /// <inheritdoc/>
    public ValueTask<ErrorOr<bool>> TryStartChannelCheckAsync(ChannelId channel, DateTime nowUtc, DateTime nextCheckAtUtc, CancellationToken ct) =>
        inner.TryStartChannelCheckAsync(channel, nowUtc, nextCheckAtUtc, ct);
}
