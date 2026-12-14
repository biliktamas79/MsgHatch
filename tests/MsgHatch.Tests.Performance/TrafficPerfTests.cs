using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Traffic;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Tests.Performance;

/// <summary>
/// One recorded try through the traffic wrapper of the outbox dispatch store, against the same call with no traffic
/// monitoring (section 4.11, D343). The inner store does nothing, and the logging wrappers are off, so the difference is
/// the cost of a count. The key of the count has a counter in each bucket after the first 16 seconds of the run.
/// </summary>
#pragma warning disable CA1001 // BenchmarkDotNet owns the lifetime: GlobalSetup and GlobalCleanup
[MemoryDiagnoser]
public class TrafficPerfTests
{
    private readonly PerfOutboxStore _inner = PerfOutboxStore.EachClaim(1);
    private readonly OutgoingMessage _message = MessageOf();
    private PublishTry _try = null!;
    private ServiceProvider _withTraffic = null!;
    private ServiceProvider _withNoTraffic = null!;
    private IOutboxDispatchStore _counted = null!;
    private IOutboxDispatchStore _plain = null!;
    private FakeTimeProvider _time = null!;
    private ServiceProvider? _monitored;
    private IOutboxDispatchStore _monitoredStore = null!;
    private CancellationTokenSource? _stop;
    private Task? _monitor;
    private IAsyncEnumerator<FailureOr<TrafficSecond>> _watch = null!;

    [GlobalSetup(Targets = [nameof(RecordTryAsync_NoTrafficMonitoring), nameof(RecordTryAsync_OneCount)])]
    public void Setup()
    {
        _try = new PublishTry
        {
            OutgoingMessageId = _message.Delivery.Id,
            TryNumber = 1,
            StartedAtUtc = DateTime.UnixEpoch,
            FinishedAtUtc = DateTime.UnixEpoch,
            Outcome = PublishOutcome.Succeeded,
            ProviderMessageId = null,
            ErrorCode = null,
            ErrorName = null,
            ErrorMessage = null,
        };
        _withTraffic = Build(traffic: true);
        _withNoTraffic = Build(traffic: false);
        _counted = _withTraffic.GetRequiredService<IOutboxDispatchStore>();
        _plain = _withNoTraffic.GetRequiredService<IOutboxDispatchStore>();
        if (ReferenceEquals(_counted, _inner) || !ReferenceEquals(_plain, _inner))
        {
            throw new InvalidOperationException("The traffic setup is not as the benchmark expects.");
        }
    }

    [GlobalSetup(Target = nameof(CloseSecond_OneTenantWithAResolver))]
    public void SetupMonitor()
    {
        Setup();
        _time = new FakeTimeProvider(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<TimeProvider>(_time);
        services.AddLogging(static logging => logging.SetMinimumLevel(LogLevel.Information));
        services.AddMsgHatch(static o => o.EnableLogging = false).UseOutboxStore((_, _) => _inner).UseOutboxDispatchStore(_ => _inner)
            .UseTrafficMonitoring();
        services.Replace(ServiceDescriptor.Singleton<ITrafficScopeResolver>(new OneCompanyResolver()));
        _monitored = services.BuildServiceProvider();
        _monitoredStore = _monitored.GetRequiredService<IOutboxDispatchStore>();
        _stop = new CancellationTokenSource();
        _monitor = _monitored.GetRequiredService<ITrafficMonitor>().RunAsync(_stop.Token).AsTask();
        _watch = _monitored.GetRequiredService<ITrafficQueries>().WatchAsync("north", null, _stop.Token).GetAsyncEnumerator(_stop.Token);
        for (var second = 0; second < 4; second++)
        {
            CloseSecond_OneTenantWithAResolver();
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _withTraffic.Dispose();
        _withNoTraffic.Dispose();
        if (_monitored is not null)
        {
            _stop!.Cancel();
            _monitor!.GetAwaiter().GetResult();
            _watch!.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _monitored.Dispose();
            _stop.Dispose();
        }
    }

    /// <summary>
    /// One try of one tenant counts, and the clock advances by 1 second. The call waits for the closed second on a watch, so
    /// the tick of the monitor, with its resolver call for the tenant, runs inside the measured call.
    /// </summary>
    [Benchmark]
    public FailureOr<TrafficSecond> CloseSecond_OneTenantWithAResolver()
    {
        _monitoredStore.RecordTryAsync(_message, _try, null, default).GetAwaiter().GetResult();
        var next = _watch.MoveNextAsync();
        _time.Advance(TimeSpan.FromSeconds(1));
        return next.AsTask().GetAwaiter().GetResult() ? _watch.Current : throw new InvalidOperationException("The watch ended.");
    }

    private sealed class OneCompanyResolver : ITrafficScopeResolver
    {
        private static readonly IReadOnlyList<string?> _companies = ["100"];

        public ValueTask<IReadOnlyList<string?>> CompaniesOfAsync(TenantKey tenant, IReadOnlyList<DeliveryTarget> targets, CancellationToken ct) =>
            ValueTask.FromResult(_companies);
    }

    [Benchmark(Baseline = true)]
    public Failure? RecordTryAsync_NoTrafficMonitoring() => _plain.RecordTryAsync(_message, _try, null, default).GetAwaiter().GetResult();

    [Benchmark]
    public Failure? RecordTryAsync_OneCount() => _counted.RecordTryAsync(_message, _try, null, default).GetAwaiter().GetResult();

    private ServiceProvider Build(bool traffic)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddLogging(static logging => logging.SetMinimumLevel(LogLevel.Information));
        var builder = services.AddMsgHatch(static o => o.EnableLogging = false).UseOutboxStore((_, _) => _inner).UseOutboxDispatchStore(_ => _inner);
        if (traffic)
        {
            builder.UseTrafficMonitoring();
        }

        return services.BuildServiceProvider();
    }

    private static OutgoingMessage<PerfEnvelope> MessageOf() =>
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
                NextTryAtUtc = DateTime.UnixEpoch,
                LeaseUntilUtc = null,
                ExpiresAtUtc = null,
                LastError = null,
            },
            SourceMessageId: Guid.NewGuid(), Tenant: new TenantId("north"), PerfChannel.Type, PerfChannel.Id,
            new DeliveryTarget(DeliveryTargetKind.Company, "100"), "Perf:PerfEnvelope", ContentVersion: 1, MessageFlags.None,
            TraceParent: null, Trace: null, new PerfEnvelope("Your order is on its way."));
}
