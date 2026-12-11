using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Management;

namespace MsgHatch.Tests.Performance;

/// <summary>
/// The outbox of the dispatch benchmarks, in both parts. A claim gives a batch of messages that the store made before
/// the measurement, and the store records nothing, so the store allocates nothing and keeps no message. With
/// <see cref="ClaimOnce"/>, only the next claim gives the batch, and the claims after it give no message. A store with a
/// trace context gives it to each message of the batch.
/// </summary>
public sealed class PerfOutboxStore
    : IOutboxStore, IOutboxDispatchStore, IOutboxHousekeepingStore, IChannelStateStore, IStoreHealthCheck
{
    private static readonly ValueTask<Failure?> _none = ValueTask.FromResult<Failure?>(null);
    private static readonly ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> _empty =
        ValueTask.FromResult(FailureOr<ClaimResult<OutgoingMessage>>.ForValue(new ClaimResult<OutgoingMessage>([], NextDueAtUtc: null)));

    private static readonly ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> _noDownChannels =
        ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelDown>>.ForValue([]));

    private readonly ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> _batch;
    private readonly bool _always;
    private int _armed;

    private PerfOutboxStore(int batchSize, bool always, string? traceParent = null)
    {
        _always = always;
        var leaseUntilUtc = new DateTime(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        OutgoingMessage[] messages = [.. Enumerable.Range(1, batchSize).Select(user => MessageOf(user, leaseUntilUtc, traceParent))];
        _batch = ValueTask.FromResult(FailureOr<ClaimResult<OutgoingMessage>>.ForValue(new ClaimResult<OutgoingMessage>(messages, NextDueAtUtc: null)));
    }

    /// <summary>A store whose each claim gives the batch.</summary>
    public static PerfOutboxStore EachClaim(int batchSize) => new(batchSize, always: true);

    /// <summary>A store whose each claim gives the batch, with the trace context on each message.</summary>
    public static PerfOutboxStore EachClaimWithATraceContext(int batchSize, string traceParent) => new(batchSize, always: true, traceParent);

    /// <summary>A store whose claim gives the batch only after <see cref="ClaimOnce"/>.</summary>
    public static PerfOutboxStore AfterArm(int batchSize) => new(batchSize, always: false);

    /// <summary>Lets the next claim give the batch.</summary>
    public void ClaimOnce() => Volatile.Write(ref _armed, 1);

    public ValueTask<Failure?> AddAsync(IReadOnlyList<OutgoingMessage> messages, CancellationToken ct) => _none;

    public ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync(
        ChannelId channel, int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        _always || Interlocked.Exchange(ref _armed, 0) == 1 ? _batch : _empty;

    public ValueTask<Failure?> RecordTryAsync(OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct) => _none;

    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<int>.ForValue(0));

    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct) => ValueTask.FromResult(FailureOr<int>.ForValue(0));

    public ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> QueryAsync(OutboxQuery query, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<MessagePage<OutgoingMessageSummary>>.ForValue(new MessagePage<OutgoingMessageSummary>([], Next: null)));

    public ValueTask<FailureOr<OutgoingMessageHistory?>> GetAsync(Guid id, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<OutgoingMessageHistory?>.ForValue(null));

    public ValueTask<FailureOr<int>> RetryAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, int addedTries, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<int>.ForValue(0));

    public ValueTask<FailureOr<int>> CancelAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<int>.ForValue(0));

    public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<MessageCount>>.ForValue([]));

    public ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<int>.ForValue(0));

    public ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> GetDownChannelsAsync(CancellationToken ct) => _noDownChannels;

    public ValueTask<FailureOr<bool>> SetChannelDownAsync(ChannelDown down, CancellationToken ct) => ValueTask.FromResult(FailureOr<bool>.ForValue(false));

    public ValueTask<FailureOr<bool>> SetChannelUpAsync(ChannelId channel, ChannelDownReason? reason, DateTime upAtUtc, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<bool>.ForValue(false));

    public ValueTask<FailureOr<IReadOnlyList<ChannelState>>> GetChannelStatesAsync(DateTime fromUtc, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelState>>.ForValue([]));

    public ValueTask<FailureOr<bool>> TryStartChannelCheckAsync(ChannelId channel, DateTime nowUtc, DateTime nextCheckAtUtc, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<bool>.ForValue(false));

    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);

    private static OutgoingMessage<PerfEnvelope> MessageOf(int user, DateTime leaseUntilUtc, string? traceParent) =>
        new(
            SchemaVersion: 1,
            new DeliveryState
            {
                Id = Guid.NewGuid(),
                Status = DeliveryStatus.Pending,
                TryCount = 0,
                MaxTryCount = 8,
                CreatedAtUtc = DateTime.UnixEpoch,
                LastTryAtUtc = null,
                NextTryAtUtc = leaseUntilUtc,
                LeaseUntilUtc = leaseUntilUtc,
                ExpiresAtUtc = null,
                LastError = null,
            },
            SourceMessageId: Guid.NewGuid(), Tenant: null, PerfChannel.Type, PerfChannel.Id, new DeliveryTarget(DeliveryTargetKind.User, $"u{user}"),
            "Perf:PerfEnvelope", ContentVersion: 1, MessageFlags.None, traceParent, Trace: null, new PerfEnvelope("Your order is on its way."));
}
