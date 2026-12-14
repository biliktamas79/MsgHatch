using System.Runtime.CompilerServices;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The traffic wrapper of the outbox dispatch store (D343). Each member calls the inner store, and returns its result
/// with no change. A try counts after the inner store records it with no error, so the second call of the loop after an
/// error of the store counts the try only one time. The tries <c>Suppressed</c> and <c>Expired</c> count too, because the
/// loop records them with no call of the transport.
/// </summary>
internal sealed class TrafficOutboxDispatchStore(IOutboxDispatchStore inner, TrafficCounter counter)
    : DisposeForwarding(inner), IOutboxDispatchStore, IOutboxHousekeepingStore, IChannelStateStore, IStoreHealthCheck
{
    private IOutboxHousekeepingStore Housekeeping => (IOutboxHousekeepingStore)inner;

    private IChannelStateStore ChannelStates => (IChannelStateStore)inner;

    private IStoreHealthCheck Health => (IStoreHealthCheck)inner;

    public ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync(
        ChannelId channel, int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        inner.ClaimDueAsync(channel, maxCount, nowUtc, lease, ct);

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> RecordTryAsync(OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        var error = await inner.RecordTryAsync(message, publishTry, nextTryAtUtc, ct);
        if (error is null)
        {
            counter.AddTry(message, publishTry.Outcome);
        }

        return error;
    }

    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct) =>
        inner.ReleaseAsync(messages, nowUtc, ct);

    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct) => Housekeeping.DeleteTestDataAsync(ct);

    public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) => ChannelStates.CountAsync(query, ct);

    public ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) =>
        Housekeeping.PurgeAsync(finishedBeforeUtc, maxCount, ct);

    public ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> GetDownChannelsAsync(CancellationToken ct) => ChannelStates.GetDownChannelsAsync(ct);

    public ValueTask<FailureOr<bool>> SetChannelDownAsync(ChannelDown down, CancellationToken ct) => ChannelStates.SetChannelDownAsync(down, ct);

    public ValueTask<FailureOr<bool>> SetChannelUpAsync(ChannelId channel, ChannelDownReason? reason, DateTime upAtUtc, CancellationToken ct) =>
        ChannelStates.SetChannelUpAsync(channel, reason, upAtUtc, ct);

    public ValueTask<FailureOr<IReadOnlyList<ChannelState>>> GetChannelStatesAsync(DateTime fromUtc, CancellationToken ct) =>
        ChannelStates.GetChannelStatesAsync(fromUtc, ct);

    public ValueTask<FailureOr<bool>> TryStartChannelCheckAsync(ChannelId channel, DateTime nowUtc, DateTime nextCheckAtUtc, CancellationToken ct) =>
        ChannelStates.TryStartChannelCheckAsync(channel, nowUtc, nextCheckAtUtc, ct);

    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => Health.CheckHealthAsync(ct);
}
