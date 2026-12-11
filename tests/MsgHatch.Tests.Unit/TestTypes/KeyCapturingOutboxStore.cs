using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>An outbox tenant store that keeps its tenant key, for the tests of the generic setup method. It stores nothing.</summary>
public sealed class KeyCapturingOutboxStore(TenantKey key) : IOutboxStore
{
    public TenantKey Key { get; } = key;

    public ValueTask<Failure?> AddAsync(IReadOnlyList<OutgoingMessage> messages, CancellationToken ct) =>
        ValueTask.FromResult<Failure?>(null);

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
}
