using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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

    [GlobalSetup]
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

    [GlobalCleanup]
    public void Cleanup()
    {
        _withTraffic.Dispose();
        _withNoTraffic.Dispose();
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
