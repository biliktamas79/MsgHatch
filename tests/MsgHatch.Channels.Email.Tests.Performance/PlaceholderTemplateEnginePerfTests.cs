using System.Globalization;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Templates.Placeholders;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Templates;
using MsgHatch.Templates.DependencyInjection;

namespace MsgHatch.Channels.Email.Tests.Performance;

/// <summary>
/// The placeholder engine (section 4.11): the parsing and binding of one part with and without a hit of the parsed template
/// cache, the rendering of one prepared part, and the composition of one email of 3 parts. The fixed job bounds the versions
/// that the test store makes before the measurement, and the parsed template cache clears itself at its limit (D500).
/// </summary>
[MemoryDiagnoser]
[SimpleJob(warmupCount: 5, iterationCount: 20, invocationCount: _invocationsPerIteration)]
public class PlaceholderTemplateEnginePerfTests
{
    private const int _invocationsPerIteration = 1024;
    private const int _maxInvocations = _invocationsPerIteration * 64;

    private static readonly TemplateRequest _request = new(PerfTemplateStore.Type, "en", Scope: null, "subject", TemplatePartKind.PlainText);
    private static readonly CultureInfo _culture = CultureInfo.GetCultureInfo("en");
    private static readonly PerfPayload _payload = new("Ádám & <Éva>", 3, 129.90m);
    private static readonly MessageRoute _route = new(
        new DeliveryTarget(DeliveryTargetKind.User, "1"), EmailChannel.Id, new EmailChannelSettings(), "en", "client1@acme.example",
        TemplateScope: null, Trace: null);

    private static readonly ReceivedMessage<string> _message = new(
        1, new DeliveryState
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
        Tenant: null, PerfTemplateStore.Type, 1, MessageFlags.None, TraceParent: null, "event");

    private static readonly MessageRoute[] _routes = [_route];

    private PlaceholderTemplateEngine<PerfPayload> _hits = null!;
    private PlaceholderTemplateEngine<PerfPayload> _misses = null!;
    private ITemplate<PerfPayload> _template = null!;
    private ServiceProvider _services = null!;
    private IEnvelopeComposer<string, EmailMessage> _composer = null!;

    [GlobalSetup]
    public void Setup()
    {
        var options = Options.Create(new MsgHatchOptions());
        var cacheOptions = Options.Create(new TemplateCacheOptions());
        _hits = new PlaceholderTemplateEngine<PerfPayload>(tenantStore: null, PerfTemplateStore.OneVersion(), options, cacheOptions);
        _misses = new PlaceholderTemplateEngine<PerfPayload>(tenantStore: null, PerfTemplateStore.NewVersions(_maxInvocations), options, cacheOptions);
        _template = _hits.PrepareAsync(_request, default).GetAwaiter().GetResult().Value;
        _composer = ComposerOfTheSetup();
    }

    [GlobalCleanup]
    public void Cleanup() => _services.Dispose();

    [Benchmark(Baseline = true)]
    public FailureOr<ITemplate<PerfPayload>> PrepareAsync_ParsedTemplateCacheHit() =>
        _hits.PrepareAsync(_request, default).GetAwaiter().GetResult();

    [Benchmark]
    public FailureOr<ITemplate<PerfPayload>> PrepareAsync_ParsedTemplateCacheMiss() =>
        _misses.PrepareAsync(_request, default).GetAwaiter().GetResult();

    [Benchmark]
    public FailureOr<string> RenderAsync_OnePart() =>
        _template.RenderAsync(_payload, _culture, default).GetAwaiter().GetResult();

    [Benchmark]
    public FailureOr<IReadOnlyList<FailureOr<EmailMessage>>> ComposeAsync_OneEmail() =>
        _composer.ComposeAsync(_message, _routes, default).GetAwaiter().GetResult();

    private IEnvelopeComposer<string, EmailMessage> ComposerOfTheSetup()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddMsgHatch(static o => o.EnableLogging = false)
            .UseTemplateStore(static _ => PerfTemplateStore.OneVersion())
            .AddMessage(PerfTemplateStore.Type.Name, 1, PerfJson.Default.String, static m => m
                .WithPayload<PerfPayload>(static (_, _) => new PerfPayloadLoader(), static p => p.AsEmail("PerfEmail")));
        _services = services.BuildServiceProvider();
        return _services.CreateScope().ServiceProvider.GetRequiredService<IEnvelopeComposer<string, EmailMessage>>();
    }
}
