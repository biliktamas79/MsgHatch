using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Health;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Templates;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Placeholders;

namespace MsgHatch.Channels.Email.DependencyInjection;

/// <summary>
/// The setup methods of the email package (section 4.7, D60, D61, D215). <c>AsEmail</c> extends the payload builder of
/// <c>WithPayload</c> (D136), so that C# infers the event type and the payload type of a call. The template stores come
/// from the setup methods of <c>MsgHatch.Templates</c> (D212).
/// </summary>
public static class EmailExtensions
{
    /// <summary>
    /// Selects an email client, with its logging wrapper, and <see cref="EmailTransport"/> as the transport of the email
    /// channel, with its logging wrapper (D129). The host is then a publisher of the email channel (D101). It also
    /// registers the email channel, so that a publisher host with no message type binds the options of the channel.
    /// </summary>
    /// <typeparam name="TClient">The client type, a thread-safe singleton.</typeparam>
    /// <param name="builder">The builder of the setup.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseEmailClient<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TClient>(this MsgHatchBuilder builder)
        where TClient : class, IEmailClient =>
        builder.UseEmailClient(static services => ActivatorUtilities.CreateInstance<TClient>(services));

    /// <summary>Selects an email client with a factory, for example for a test substitute, and the email transport.</summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="factory">The factory of the client.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder UseEmailClient(this MsgHatchBuilder builder, Func<IServiceProvider, IEmailClient> factory)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(factory);
        builder.Services.AddSingleton(services => EmailLoggers.Wrap(services, factory(services)));
        return AddEmailChannel(builder).UseTransport(
            static services => new EmailTransport(services.GetRequiredService<IEmailClient>(), services.GetService<IAttachmentStore>()));
    }

    /// <summary>
    /// Adds the health check of the email channel with <c>WithChannelHealthCheck</c> (D432): the registration
    /// <c>msghatch-channel-Email</c>, with the options of the configuration section <c>ChannelCheck:Email</c>.
    /// </summary>
    /// <param name="builder">The builder of the setup.</param>
    /// <param name="configure">The change of the options of the check, which wins over the configuration.</param>
    /// <returns>The builder.</returns>
    public static MsgHatchBuilder WithEmailHealthCheck(this MsgHatchBuilder builder, Action<ChannelCheckOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithChannelHealthCheck(EmailChannel.Id, configure);
    }

    /// <summary>
    /// Registers the message type on the email channel for one payload type, with
    /// <see cref="EmailComposer{TEvent, TPayload}"/> and the placeholder engine (section 4.7). The composer gets the
    /// payload loader of <c>WithPayload</c> (D136), and the sender options of the registration (D354). The content type is
    /// <c>Email:{name}</c>. The envelope is the library type <see cref="EmailMessage"/>, so the registration needs no
    /// version and no JSON type information (D17).
    /// </summary>
    /// <typeparam name="TEvent">The type of the domain event.</typeparam>
    /// <typeparam name="TPayload">The payload type, with the placeholder writer of the source generator.</typeparam>
    /// <param name="payload">The builder of the payload type.</param>
    /// <param name="name">The name of the registration.</param>
    /// <param name="configure">The configuration of the retry options of this registration.</param>
    /// <param name="sender">
    /// The change of the sender options of this registration. A value from this action wins over the sections
    /// <c>EmailSender</c> and <c>EmailSender:{name}</c> under the root of <c>AddMsgHatch</c>.
    /// </param>
    /// <param name="attachments">
    /// The attachments of the emails (D607), or null for none. A registration with attachments needs an attachment store
    /// and an <c>Expiry</c> of its retry options (D609).
    /// </param>
    /// <returns>The builder of the payload type.</returns>
    public static PayloadBuilder<TEvent, TPayload> AsEmail<TEvent, TPayload>(
        this PayloadBuilder<TEvent, TPayload> payload, string name, Action<ChannelBuilder<EmailMessage>>? configure = null,
        Action<EmailSenderOptions>? sender = null, Action<EmailAttachmentBuilder<TPayload>>? attachments = null)
        where TPayload : IPlaceholderPayload<TPayload>
    {
        ArgumentNullException.ThrowIfNull(payload);
        return Register(payload, name, PlaceholderTemplates.EngineName, PlaceholderTemplates.Engine<TPayload>, configure, sender, attachments);
    }

    /// <summary>
    /// Registers the message type on the email channel for one payload type, with another template engine (D44, D216),
    /// for example the Liquid engine, or a test substitute. The email registrations of one payload type must select
    /// the same factory object (D62).
    /// </summary>
    /// <typeparam name="TEvent">The type of the domain event.</typeparam>
    /// <typeparam name="TPayload">The payload type.</typeparam>
    /// <param name="payload">The builder of the payload type.</param>
    /// <param name="name">The name of the registration.</param>
    /// <param name="engine">The factory of the engine of one tenant key.</param>
    /// <param name="configure">The configuration of the retry options of this registration.</param>
    /// <param name="sender">
    /// The change of the sender options of this registration. A value from this action wins over the sections
    /// <c>EmailSender</c> and <c>EmailSender:{name}</c> under the root of <c>AddMsgHatch</c>.
    /// </param>
    /// <param name="attachments">
    /// The attachments of the emails (D607), or null for none. A registration with attachments needs an attachment store
    /// and an <c>Expiry</c> of its retry options (D609).
    /// </param>
    /// <returns>The builder of the payload type.</returns>
    public static PayloadBuilder<TEvent, TPayload> AsEmail<TEvent, TPayload>(
        this PayloadBuilder<TEvent, TPayload> payload, string name, ITemplateEngineFactory engine,
        Action<ChannelBuilder<EmailMessage>>? configure = null, Action<EmailSenderOptions>? sender = null,
        Action<EmailAttachmentBuilder<TPayload>>? attachments = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        return Register(payload, name, engine.Name, engine.Create<TPayload>, configure, sender, attachments);
    }

    private static MsgHatchBuilder AddEmailChannel(MsgHatchBuilder builder) =>
        builder.AddChannelType(EmailChannel.Descriptor, 1, EmailJson.Default.EmailChannelSettings, new EmailChannelSettingsValidator());

    private static PayloadBuilder<TEvent, TPayload> Register<TEvent, TPayload>(
        PayloadBuilder<TEvent, TPayload> payload, string name, string engineName, Func<IServiceProvider, TenantKey, ITemplateEngine<TPayload>> engine,
        Action<ChannelBuilder<EmailMessage>>? configure, Action<EmailSenderOptions>? sender, Action<EmailAttachmentBuilder<TPayload>>? attachments)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var contentType = $"{EmailChannel.Id.Name}:{name}";
        AddEmailChannel(payload.Parent);
        AddSenderOptions(payload.Parent, contentType, name, sender);
        var files = new EmailAttachmentBuilder<TPayload>();
        attachments?.Invoke(files);
        if (files.HasAttachments)
        {
            AddAttachmentOptions(payload.Parent, contentType);
        }

        return payload.AddTemplateEngine(contentType, engineName, PartsOf(files), engine).AsChannel(
            EmailChannel.Id, name, 1, EmailJson.Default.EmailMessage,
            (tenantServices, key) => new EmailComposer<TEvent, TPayload>(
                tenantServices.GetRequiredService<IPayloadLoader<TEvent, TPayload>>(), tenantServices.GetRequiredService<ITemplateEngine<TPayload>>(),
                tenantServices.GetRequiredService<IOptionsMonitor<EmailSenderOptions>>().Get(contentType),
                files.HasAttachments ? AttachmentSetupOf(tenantServices, key, files) : null),
            configure: configure);
    }

    /// <summary>
    /// The parts of the email, the declared rendered attachments, and the list of the static attachments, each an optional
    /// <c>PlainText</c> part (D220, D607, D614).
    /// </summary>
    private static TemplatePart[] PartsOf<TPayload>(EmailAttachmentBuilder<TPayload> files) =>
        files.Rendered.Count == 0 && !files.HasStaticAttachments
            ? EmailChannel.TemplateParts
            :
            [
                .. EmailChannel.TemplateParts,
                .. files.Rendered.Select(static rendered => new TemplatePart(rendered.Part, TemplatePartKind.PlainText)),
                .. files.HasStaticAttachments ? [new TemplatePart(EmailChannel.AttachmentsPart, TemplatePartKind.PlainText)] : Array.Empty<TemplatePart>(),
            ];

    private static EmailAttachmentSetup<TPayload> AttachmentSetupOf<TPayload>(IServiceProvider services, TenantKey key, EmailAttachmentBuilder<TPayload> files) =>
        new(
            files, services.GetRequiredService<IAttachmentStore>(), services.GetRequiredService<IOptions<EmailAttachmentOptions>>().Value,
            files.HasStaticAttachments ? TemplateSelector.For(services, key) : null);

    /// <summary>
    /// Records the content type for the expiry check and the purge (D608, D609), and binds the shared limits of the
    /// attachments from the section <c>EmailAttachments</c> under the root of <c>AddMsgHatch</c> (D610).
    /// </summary>
    private static void AddAttachmentOptions(MsgHatchBuilder builder, string contentType)
    {
        builder.AddAttachmentContentType(contentType);
        if (builder.Services.Any(static descriptor => descriptor.ServiceType == typeof(IValidateOptions<EmailAttachmentOptions>)))
        {
            return;
        }

        builder.Services.AddOptions<EmailAttachmentOptions>().BindConfiguration(builder.SectionPathOf(EmailAttachmentOptions.SectionKey)).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<EmailAttachmentOptions>, EmailAttachmentOptionsValidator>();
    }

    private static void AddSenderOptions(MsgHatchBuilder builder, string contentType, string name, Action<EmailSenderOptions>? sender)
    {
        var options = builder.Services.AddOptions<EmailSenderOptions>(contentType)
            .BindConfiguration(builder.SectionPathOf(EmailSenderOptions.SectionKey))
            .BindConfiguration($"{builder.SectionPathOf(EmailSenderOptions.SectionKey)}:{name}");
        if (sender is not null)
        {
            options.Configure(sender);
        }

        options.ValidateOnStart();
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<EmailSenderOptions>, EmailSenderOptionsValidator>());
    }
}
