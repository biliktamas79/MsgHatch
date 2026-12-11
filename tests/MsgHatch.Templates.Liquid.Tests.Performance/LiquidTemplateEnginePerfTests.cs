using System.Globalization;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Templates;
using MsgHatch.Templates.DependencyInjection;

namespace MsgHatch.Templates.Liquid.Tests.Performance;

/// <summary>
/// The Liquid engine (section 4.11), with the parts of the placeholder engine benchmark: the parsing of one part with and
/// without a hit of the parsed template cache, the rendering of one prepared part with and without a <c>render</c> partial,
/// and the composition of one email of 3 parts. The engine class is internal, so the setup methods build it with
/// <c>AsEmail</c> and <c>LiquidTemplates.Engine</c>, with the logging wrappers off. The fixed job bounds the versions that
/// the test store makes before the measurement, and the parsed template cache clears itself at its limit (D500).
/// </summary>
[MemoryDiagnoser]
[SimpleJob(warmupCount: 5, iterationCount: 20, invocationCount: _invocationsPerIteration)]
public class LiquidTemplateEnginePerfTests
{
    private const int _invocationsPerIteration = 1024;
    private const int _maxInvocations = _invocationsPerIteration * 64;
    private const string _renderedSubject = "Order Ádám & <Éva>: 3 items";

    private static readonly TemplateRequest _request = new(PerfTemplateStore.Type, "en", Scope: null, "subject", TemplatePartKind.PlainText);
    private static readonly TemplateRequest _requestWithPartial = new(
        PerfTemplateStore.Type, "en", Scope: null, PerfTemplateStore.SubjectWithPartial, TemplatePartKind.PlainText);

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

    private ServiceProvider _hitServices = null!;
    private ServiceProvider _missServices = null!;
    private ITemplateEngine<PerfPayload> _hits = null!;
    private ITemplateEngine<PerfPayload> _misses = null!;
    private ITemplate<PerfPayload> _template = null!;
    private ITemplate<PerfPayload> _templateWithPartial = null!;
    private IEnvelopeComposer<string, EmailMessage> _composer = null!;

    [GlobalSetup]
    public void Setup()
    {
        _hitServices = ServicesOf(PerfTemplateStore.OneVersion());
        _missServices = ServicesOf(PerfTemplateStore.NewVersions(_maxInvocations));
        var hitScope = _hitServices.CreateScope().ServiceProvider;
        _hits = hitScope.GetRequiredService<ITemplateEngine<PerfPayload>>();
        _misses = _missServices.CreateScope().ServiceProvider.GetRequiredService<ITemplateEngine<PerfPayload>>();
        _composer = hitScope.GetRequiredService<IEnvelopeComposer<string, EmailMessage>>();
        _template = PreparedSubjectOf(_request);
        _templateWithPartial = PreparedSubjectOf(_requestWithPartial);
        RequireOneEmail(ComposeAsync_OneEmail());
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _hitServices.Dispose();
        _missServices.Dispose();
    }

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
    public FailureOr<string> RenderAsync_OnePartWithRenderPartial() =>
        _templateWithPartial.RenderAsync(_payload, _culture, default).GetAwaiter().GetResult();

    [Benchmark]
    public FailureOr<IReadOnlyList<FailureOr<EmailMessage>>> ComposeAsync_OneEmail() =>
        _composer.ComposeAsync(_message, _routes, default).GetAwaiter().GetResult();

    private static ServiceProvider ServicesOf(PerfTemplateStore store)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddMsgHatch(static o => o.EnableLogging = false)
            .UseTemplateStore(_ => store)
            .AddMessage(PerfTemplateStore.Type.Name, 1, PerfJson.Default.String, static m => m
                .WithPayload<PerfPayload>(static (_, _) => new PerfPayloadLoader(), static p => p.AsEmail("PerfEmail", LiquidTemplates.Engine)));
        return services.BuildServiceProvider();
    }

    private ITemplate<PerfPayload> PreparedSubjectOf(TemplateRequest request)
    {
        var template = _hits.PrepareAsync(request, default).GetAwaiter().GetResult();
        if (template.IsFailure || template.Value.RenderAsync(_payload, _culture, default).GetAwaiter().GetResult() is not { IsSuccess: true, Value: _renderedSubject })
        {
            throw new InvalidOperationException($"The {request.Part} template of the benchmark must render the subject of the payload with no error.");
        }

        return template.Value;
    }

    private static void RequireOneEmail(FailureOr<IReadOnlyList<FailureOr<EmailMessage>>> composed)
    {
        if (composed.IsFailure || composed.Value is not [{ IsSuccess: true }])
        {
            throw new InvalidOperationException("The composer of the benchmark must make one email with no error.");
        }
    }
}
