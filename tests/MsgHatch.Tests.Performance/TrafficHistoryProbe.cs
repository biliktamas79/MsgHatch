using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Tests.Performance;

/// <summary>
/// The memory of the history of the traffic monitor (section 4.11, D343): the bytes that a kept second of one tenant keeps
/// after a full garbage collection, for an idle second and for a busy second. BenchmarkDotNet counts the allocated bytes
/// and not the kept bytes, so the probe runs with the argument <c>--traffic-history</c>, with the fake clock. A busy
/// second has 2 received rows, and 6 outgoing rows of 3 message types on 2 channels, each for its own company.
/// </summary>
internal static class TrafficHistoryProbe
{
    public const string Argument = "--traffic-history";

    private const int _tenants = 20;
    private const int _seconds = 600;
    private static readonly string[] _types = ["A", "B", "C"];
    private static readonly ChannelId[] _channels = [new("Email"), new("SignalR")];

    public static async Task RunAsync()
    {
        Console.WriteLine($"Idle tenant-second: {await BytesOfATenantSecondAsync(busy: false):0} B");
        Console.WriteLine($"Busy tenant-second: {await BytesOfATenantSecondAsync(busy: true):0} B");
    }

    /// <summary>The kept bytes of 600 closed seconds of 20 tenants, divided by the tenant-seconds.</summary>
    private static async Task<double> BytesOfATenantSecondAsync(bool busy)
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection([new("MsgHatch:Traffic:HistorySeconds", "3600")]).Build());
        services.AddSingleton<TimeProvider>(time);
        services.AddLogging(static logging => logging.SetMinimumLevel(LogLevel.Warning));
        services.AddMsgHatch(static o => o.EnableLogging = false).UseTrafficMonitoring()
            .UseInboxDispatchStore(static _ => new PerfInboxStore()).UseOutboxDispatchStore(static _ => PerfOutboxStore.EachClaim(1));
        await using var provider = services.BuildServiceProvider();
        var inbox = provider.GetRequiredService<MsgHatch.Domain.Inbox.IInboxDispatchStore>();
        var outbox = provider.GetRequiredService<IOutboxDispatchStore>();
        using var stop = new CancellationTokenSource();
        var monitor = provider.GetRequiredService<ITrafficMonitor>().RunAsync(stop.Token).AsTask();
        var watch = provider.GetRequiredService<ITrafficQueries>().WatchAsync("t0", null, stop.Token).GetAsyncEnumerator(stop.Token);
        var traffic = busy ? BusyTraffic() : ([], []);
        await CountAndCloseAsync(time, watch, inbox, outbox, (FirstCounts(), []), seconds: 1);
        await CountAndCloseAsync(time, watch, inbox, outbox, traffic, seconds: 20);
        var before = GC.GetTotalMemory(forceFullCollection: true);

        await CountAndCloseAsync(time, watch, inbox, outbox, traffic, _seconds);

        var after = GC.GetTotalMemory(forceFullCollection: true);
        await stop.CancelAsync();
        await monitor;
        GC.KeepAlive(provider);
        return (after - before) / (double)(_seconds * _tenants);
    }

    /// <summary>Counts the traffic of each second, closes the seconds one at a time, and reads each second of the watch.</summary>
    private static async Task CountAndCloseAsync(
        FakeTimeProvider time, IAsyncEnumerator<FailureOr<TrafficSecond>> watch, MsgHatch.Domain.Inbox.IInboxDispatchStore inbox,
        IOutboxDispatchStore outbox, (ReceivedMessage[] Received, OutgoingMessage[] Outgoing) messages, int seconds)
    {
        for (var second = 0; second < seconds; second++)
        {
            foreach (var received in messages.Received)
            {
                await inbox.CompleteAsync(received, DateTime.UnixEpoch, default);
            }

            foreach (var outgoing in messages.Outgoing)
            {
                await outbox.RecordTryAsync(outgoing, TryOf(outgoing), null, default);
            }

            var next = watch.MoveNextAsync();
            time.Advance(TimeSpan.FromSeconds(1));
            await next;
        }
    }

    private static TenantId[] Tenants() => [.. Enumerable.Range(0, _tenants).Select(static index => new TenantId($"t{index}"))];

    /// <summary>One count of each tenant, so the monitor knows each tenant.</summary>
    private static ReceivedMessage[] FirstCounts() => [.. Tenants().Select(static tenant => ReceivedOf(tenant, "A"))];

    /// <summary>The traffic of a busy second of each tenant.</summary>
    private static (ReceivedMessage[] Received, OutgoingMessage[] Outgoing) BusyTraffic() =>
    (
        [.. Tenants().SelectMany(static tenant => _types.Take(2).Select(type => ReceivedOf(tenant, type)))],
        [.. Tenants().SelectMany(static tenant => _types.SelectMany(type => _channels.Select((channel, index) => OutgoingOf(tenant, type, channel, $"{type}{index}"))))]
    );

    private static ReceivedMessage<PerfEnvelope> ReceivedOf(TenantId tenant, string type) =>
        new(
            SchemaVersion: 1, StateOf(), tenant, new MessageType(type), ContentVersion: 1, MessageFlags.None, TraceParent: null,
            new PerfEnvelope("event"));

    private static OutgoingMessage<PerfEnvelope> OutgoingOf(TenantId tenant, string type, ChannelId channel, string company) =>
        new(
            SchemaVersion: 1, StateOf(), SourceMessageId: Guid.NewGuid(), tenant, new MessageType(type), channel,
            new DeliveryTarget(DeliveryTargetKind.Company, company), "Perf:PerfEnvelope", ContentVersion: 1, MessageFlags.None,
            TraceParent: null, Trace: null, new PerfEnvelope("text"));

    private static PublishTry TryOf(OutgoingMessage message) =>
        new()
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = 1,
            StartedAtUtc = DateTime.UnixEpoch,
            FinishedAtUtc = DateTime.UnixEpoch,
            Outcome = PublishOutcome.Succeeded,
            ProviderMessageId = null,
            ErrorCode = null,
            ErrorName = null,
            ErrorMessage = null,
        };

    private static DeliveryState StateOf() =>
        new()
        {
            Id = Guid.NewGuid(),
            Status = DeliveryStatus.Pending,
            TryCount = 0,
            MaxTryCount = 8,
            CreatedAtUtc = DateTime.UnixEpoch,
            LastTryAtUtc = null,
            NextTryAtUtc = DateTime.UnixEpoch,
            LeaseUntilUtc = null,
            ExpiresAtUtc = null,
            LastError = null,
        };
}

/// <summary>An inbox dispatch store that accepts each call with no error.</summary>
internal sealed class PerfInboxStore
    : MsgHatch.Domain.Inbox.IInboxDispatchStore, MsgHatch.Domain.Inbox.IInboxHousekeepingStore, MsgHatch.Domain.Dispatch.IStoreHealthCheck
{
    public ValueTask<FailureOr<MsgHatch.Domain.Dispatch.ClaimResult<ReceivedMessage>>> ClaimDueAsync(int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) => default;

    public ValueTask<MsgHatch.Domain.Failures.Failure?> CompleteAsync(ReceivedMessage message, DateTime triedAtUtc, CancellationToken ct) => default;

    public ValueTask<MsgHatch.Domain.Failures.Failure?> FailAsync(ReceivedMessage message, string error, DateTime triedAtUtc, DateTime? nextTryAtUtc, CancellationToken ct) => default;

    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct) => default;

    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct) => default;

    public ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) => default;

    public ValueTask<MsgHatch.Domain.Failures.Failure?> CheckHealthAsync(CancellationToken ct) => default;
}
