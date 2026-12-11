using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Management;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>An outbox dispatch store for the tests of the generic setup method. It claims, records, and changes nothing.</summary>
public sealed class TestOutboxDispatchStore : IOutboxDispatchStore, IOutboxHousekeepingStore, IChannelStateStore, IStoreHealthCheck
{
    public ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync(
        ChannelId channel, int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<ClaimResult<OutgoingMessage>>.ForValue(new ClaimResult<OutgoingMessage>([], null)));

    public ValueTask<Failure?> RecordTryAsync(
        OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct) =>
        ValueTask.FromResult<Failure?>(null);

    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<int>.ForValue(0));

    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct) => ValueTask.FromResult(FailureOr<int>.ForValue(0));

    public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<MessageCount>>.ForValue([]));

    public ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<int>.ForValue(0));

    public ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> GetDownChannelsAsync(CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelDown>>.ForValue([]));

    public ValueTask<FailureOr<bool>> SetChannelDownAsync(ChannelDown down, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<bool>.ForValue(false));

    public ValueTask<FailureOr<bool>> SetChannelUpAsync(ChannelId channel, ChannelDownReason? reason, DateTime upAtUtc, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<bool>.ForValue(false));

    public ValueTask<FailureOr<IReadOnlyList<ChannelState>>> GetChannelStatesAsync(DateTime fromUtc, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelState>>.ForValue([]));

    public ValueTask<FailureOr<bool>> TryStartChannelCheckAsync(
        ChannelId channel, DateTime nowUtc, DateTime nextCheckAtUtc, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<bool>.ForValue(false));

    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);
}
