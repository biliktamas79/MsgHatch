using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>
/// Dispatch stores that give a complete and a try the result <c>Failure</c>, by default no error, and allocate nothing, so a
/// test can count the bytes of the traffic wrappers alone. A substitute records each call, and so allocates.
/// </summary>
public sealed class NoOpInboxDispatchStore : IInboxDispatchStore, IInboxHousekeepingStore, IStoreHealthCheck
{
    public Failure? Failure { get; set; }

    public ValueTask<FailureOr<ClaimResult<ReceivedMessage>>> ClaimDueAsync(int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) => default;

    public ValueTask<Failure?> CompleteAsync(ReceivedMessage message, DateTime triedAtUtc, CancellationToken ct) => new(Failure);

    public ValueTask<Failure?> FailAsync(ReceivedMessage message, string error, DateTime triedAtUtc, DateTime? nextTryAtUtc, CancellationToken ct) => default;

    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct) => default;

    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct) => default;

    public ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) => default;

    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => default;
}

/// <inheritdoc cref="NoOpInboxDispatchStore"/>
public sealed class NoOpOutboxDispatchStore : IOutboxDispatchStore, IOutboxHousekeepingStore, IChannelStateStore, IStoreHealthCheck
{
    public Failure? Failure { get; set; }

    public ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync(ChannelId channel, int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) => default;

    public ValueTask<Failure?> RecordTryAsync(OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct) => new(Failure);

    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct) => default;

    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct) => default;

    public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) => default;

    public ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) => default;

    public ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> GetDownChannelsAsync(CancellationToken ct) => default;

    public ValueTask<FailureOr<bool>> SetChannelDownAsync(ChannelDown down, CancellationToken ct) => default;

    public ValueTask<FailureOr<bool>> SetChannelUpAsync(ChannelId channel, ChannelDownReason? reason, DateTime upAtUtc, CancellationToken ct) => default;

    public ValueTask<FailureOr<IReadOnlyList<ChannelState>>> GetChannelStatesAsync(DateTime fromUtc, CancellationToken ct) => default;

    public ValueTask<FailureOr<bool>> TryStartChannelCheckAsync(ChannelId channel, DateTime nowUtc, DateTime nextCheckAtUtc, CancellationToken ct) => default;

    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => default;
}
