using BenchmarkDotNet.Attributes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Tests.Performance;

/// <summary>
/// One claim of the in-memory outbox (A-17) with 100 pending messages of the channel, next to 0 or 10,000 finished
/// messages. The lease is zero, so each claimed message stays due, and each claim takes the next message in the claim
/// order of D144.
/// </summary>
[MemoryDiagnoser]
public class InMemoryOutboxStorePerfTests
{
    private const int _pendingMessages = 100;

    private static readonly DateTime _nowUtc = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly InMemoryOutboxStore _store = new();

    [Params(0, 10_000)]
    public int FinishedMessages { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OutgoingMessage[] messages =
        [
            .. Enumerable.Range(1, FinishedMessages).Select(static user => MessageOf(user, DeliveryStatus.Done)),
            .. Enumerable.Range(1, _pendingMessages).Select(static user => MessageOf(user, DeliveryStatus.Pending)),
        ];
        if (_store.For(TenantKey.None).AddAsync(messages, default).AsTask().GetAwaiter().GetResult() is { } error)
        {
            throw new InvalidOperationException($"The setup could not add the messages: {error.Type}.");
        }
    }

    [Benchmark]
    public ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync_OneMessage() =>
        _store.ClaimDueAsync(PerfChannel.Id, 1, _nowUtc, TimeSpan.Zero, default);

    private static OutgoingMessage<PerfEnvelope> MessageOf(int user, DeliveryStatus status) =>
        new(
            SchemaVersion: 1,
            new DeliveryState
            {
                Id = Guid.NewGuid(),
                Status = status,
                TryCount = 0,
                MaxTryCount = 8,
                CreatedAtUtc = _nowUtc,
                LastTryAtUtc = null,
                NextTryAtUtc = _nowUtc,
                LeaseUntilUtc = null,
                ExpiresAtUtc = null,
                LastError = null,
            },
            SourceMessageId: Guid.NewGuid(), Tenant: null, PerfChannel.Type, PerfChannel.Id, new DeliveryTarget(DeliveryTargetKind.User, $"u{user}"),
            "Perf:PerfEnvelope", ContentVersion: 1, MessageFlags.None, TraceParent: null, Trace: null, new PerfEnvelope("Your order is on its way."));
}
