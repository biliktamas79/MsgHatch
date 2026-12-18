using System.Globalization;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Templates;
using MsgHatch.Templates.DependencyInjection;
using NSubstitute;

namespace MsgHatch.Channels.Email.Tests.Unit.TestTypes;

/// <summary>
/// Shared by the composer tests: a loader substitute and an engine substitute that record their calls. By default,
/// the loader gives one payload for each route with the target id as its name, and each part renders the name: the
/// subject <c>Subject {name}</c>, the html body <c>&lt;p&gt;{name}&lt;/p&gt;</c>, and the text body <c>Text {name}</c>. The
/// attachment store substitute gives the key <c>key-{content}</c> of the UTF-8 content of a file. The shared template store
/// substitute gives the static file of each entry <c>{language}:{scope}:{name}</c> of <see cref="StaticFiles"/>, with the
/// entry as its UTF-8 content, and records each lookup of a file in the same form.
/// </summary>
public sealed class ComposerDoubles
{
    public ComposerDoubles()
    {
        PrepareResult = TheTemplate;
        Loader = Substitute.For<IPayloadLoader<TestEvent, TestPayload>>();
        Loader.LoadAsync(default!, default, default).ReturnsForAnyArgs(call =>
        {
            var routes = call.ArgAt<ReadOnlyMemory<MessageRoute>>(1).ToArray();
            LoadCalls.Add(routes);
            return ValueTask.FromResult(LoadResult(routes));
        });
        Engine = Substitute.For<ITemplateEngine<TestPayload>>();
        Engine.PrepareAsync(default, default).ReturnsForAnyArgs(call =>
        {
            var request = call.ArgAt<TemplateRequest>(0);
            Prepares.Add(request);
            return ValueTask.FromResult(PrepareResult(request));
        });
        AttachmentStore = Substitute.For<IAttachmentStore>();
        AttachmentStore.SaveAsync(default, default, default, default).ReturnsForAnyArgs(static call =>
            ValueTask.FromResult(FailureOr<string>.ForValue($"key-{Encoding.UTF8.GetString(call.ArgAt<ReadOnlyMemory<byte>>(2).Span)}")));
        TemplateStore = Substitute.For<ITemplateStore>();
        TemplateStore.FindFileAsync(default, default).ReturnsForAnyArgs(call =>
        {
            var lookup = call.ArgAt<TemplateLookup>(0);
            var entry = $"{lookup.Language}:{lookup.Scope}:{lookup.Part}";
            FileLookups.Add(entry);
            return ValueTask.FromResult(
                FileError ?? FailureOr<TemplateFile?>.ForValue(StaticFiles.Contains(entry) ? new TemplateFile(new TemplateKey(entry, 1), Encoding.UTF8.GetBytes(entry)) : null));
        });
    }

    /// <summary>The shared template store, which gives only static files.</summary>
    public ITemplateStore TemplateStore { get; }

    /// <summary>The static files of the shared template store, as <c>{language}:{scope}:{name}</c>.</summary>
    public HashSet<string> StaticFiles { get; } = [];

    /// <summary>The lookups of the static files, as <c>{language}:{scope}:{name}</c>.</summary>
    public List<string> FileLookups { get; } = [];

    /// <summary>The error of each lookup of a static file, or null for none.</summary>
    public Failure? FileError { get; set; }

    public IAttachmentStore AttachmentStore { get; }

    /// <summary>The attachments of the registration, or null for none.</summary>
    public Action<EmailAttachmentBuilder<TestPayload>>? Attachments { get; set; }

    /// <summary>The configuration of the host, for example the limits of the attachments.</summary>
    public Dictionary<string, string?> Configuration { get; } = [];

    /// <summary>The tenant of the received message.</summary>
    public TenantId? Tenant { get; set; }

    public IPayloadLoader<TestEvent, TestPayload> Loader { get; }

    public ITemplateEngine<TestPayload> Engine { get; }

    public List<MessageRoute[]> LoadCalls { get; } = [];

    public List<TemplateRequest> Prepares { get; } = [];

    public List<(TestPayload Payload, TemplateRequest Request, CultureInfo Culture)> Renders { get; } = [];

    public Func<MessageRoute[], FailureOr<IReadOnlyList<TestPayload>>> LoadResult { get; set; } =
        static routes => FailureOr<IReadOnlyList<TestPayload>>.ForValue([.. routes.Select(static route => new TestPayload(route.Target.Id))]);

    public Func<TemplateRequest, FailureOr<ITemplate<TestPayload>>> PrepareResult { get; set; }

    /// <summary>The lookup that found each prepared template. By default, the language and the scope of its request.</summary>
    public Func<TemplateRequest, TemplateLookup> LookupOf { get; set; } =
        static request => new(request.Type, request.Language, request.Scope, request.Part, request.Kind);

    public Func<TemplateRequest, TestPayload, FailureOr<string>> RenderResult { get; set; } = static (request, payload) =>
        request.Part == "subject" ? $"Subject {payload.Name}"
        : request.Kind == TemplatePartKind.Html ? $"<p>{payload.Name}</p>"
        : $"Text {payload.Name}";

    /// <summary>The sender options of the registration, or null for none.</summary>
    public EmailSenderOptions? Sender { get; set; }

    /// <summary>Composes with the composer of <c>AsEmail</c> from the setup, because the composer type is internal (D380).</summary>
    public async ValueTask<FailureOr<IReadOnlyList<FailureOr<EmailMessage>>>> ComposeAsync(params MessageRoute[] routes)
    {
        var services = TestHost.CreateServices(configuration: Configuration);
        services.AddMsgHatchWithStores(enableLogging: false).UseAttachmentStore(_ => AttachmentStore).UseTemplateStore(_ => TemplateStore).AddTestEvent(m => m.WithPayload<TestPayload>(
            (_, _) => Loader,
            p => p.AsEmail(
                "TestEmail", new TestEngineFactory((_, _) => Engine),
                sender: options => (options.From, options.ReplyTo) = (Sender?.From, Sender?.ReplyTo),
                attachments: Attachments)));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IEnvelopeComposer<TestEvent, EmailMessage>>()
            .ComposeAsync(TestMessages.AReceivedMessage(new TestEvent("1001"), Tenant), routes, TestContext.Current.CancellationToken);
    }

    public FailureOr<ITemplate<TestPayload>> TheTemplate(TemplateRequest request) =>
        FailureOr<ITemplate<TestPayload>>.ForValue(new RecordingTemplate(this, request));

    private sealed class RecordingTemplate(ComposerDoubles doubles, TemplateRequest request) : ITemplate<TestPayload>
    {
        public TemplateLookup Lookup => doubles.LookupOf(request);

        public ValueTask<FailureOr<string>> RenderAsync(TestPayload payload, CultureInfo culture, CancellationToken ct)
        {
            doubles.Renders.Add((payload, request, culture));
            return ValueTask.FromResult(doubles.RenderResult(request, payload));
        }
    }
}
