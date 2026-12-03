using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.DependencyInjection;

/// <summary>The setup of one message type (section 4.7).</summary>
/// <typeparam name="TEvent">The type of the domain event.</typeparam>
public sealed class MessageBuilder<TEvent>
{
    private readonly MsgHatchBuilder _parent;
    private readonly MessageRegistration<TEvent> _registration;

    internal MessageBuilder(MsgHatchBuilder parent, MessageRegistration<TEvent> registration)
    {
        _parent = parent;
        _registration = registration;
    }

    /// <summary>The service collection, for the extension methods of other packages.</summary>
    public IServiceCollection Services => _parent.Services;

    internal MsgHatchBuilder Parent => _parent;

    internal MessageType Type => _registration.Type;

    /// <summary>Selects the router of this message type. It wins over the router of the factory of <c>UseRouter</c> (D99).</summary>
    /// <typeparam name="TRouter">The router type, a tenant service.</typeparam>
    /// <returns>This builder.</returns>
    public MessageBuilder<TEvent> WithRouter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TRouter>()
        where TRouter : class, IMessageRouter<TEvent> =>
        WithRouter(static (tenantServices, _) => ActivatorUtilities.CreateInstance<TRouter>(tenantServices));

    /// <summary>Selects the router of this message type with a factory, for example for a test substitute.</summary>
    /// <param name="factory">The factory of the router of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <returns>This builder.</returns>
    public MessageBuilder<TEvent> WithRouter(Func<IServiceProvider, TenantKey, IMessageRouter<TEvent>> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _parent.Setup.Select(typeof(IMessageRouter<TEvent>), nameof(WithRouter));
        _registration.RouterFactory = factory;
        return this;
    }

    /// <summary>Registers an old version of the domain event, with its upgrade to the current type (section 4.13).</summary>
    /// <typeparam name="TOld">The type of the old version.</typeparam>
    /// <param name="version">The old version.</param>
    /// <param name="json">The JSON type information of the old version.</param>
    /// <param name="upgrade">The upgrade from the old version to the current type.</param>
    /// <returns>This builder.</returns>
    public MessageBuilder<TEvent> WithUpgrade<TOld>(int version, JsonTypeInfo<TOld> json, Func<TOld, TEvent> upgrade)
    {
        ArgumentNullException.ThrowIfNull(upgrade);
        _parent.Setup.ContentTypes.Add(
            ContentTypeEntry.ForReceivedMessage(_registration.Type.Name, version, json));
        _registration.AddUpgrade(version, old => upgrade(((ReceivedMessage<TOld>)old).Event));
        return this;
    }

    /// <summary>
    /// Registers the payload loader of one payload type of this message type as a tenant service, with its logging
    /// wrapper. The channel packages call it for the loader of each channel registration. A second call with the same
    /// loader type adds nothing, so two channels of one payload type share one loader (D135). Another loader type for
    /// the same payload type fails the startup validation.
    /// </summary>
    /// <typeparam name="TPayload">The type of the template payload.</typeparam>
    /// <typeparam name="TLoader">The loader type, a tenant service.</typeparam>
    /// <returns>This builder.</returns>
    public MessageBuilder<TEvent> UsePayloadLoader<TPayload, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TLoader>()
        where TLoader : class, IPayloadLoader<TEvent, TPayload> =>
        _registration.TryAddLoader(typeof(TPayload), typeof(TLoader))
            ? AddPayloadLoader<TPayload>(static (tenantServices, _) => ActivatorUtilities.CreateInstance<TLoader>(tenantServices))
            : this;

    /// <summary>
    /// Registers the payload loader of one payload type with a factory, for example for a test substitute. Each call
    /// adds a loader, so a second call for the same payload type fails the startup validation (D135).
    /// </summary>
    /// <typeparam name="TPayload">The type of the template payload.</typeparam>
    /// <param name="factory">The factory of the loader of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <returns>This builder.</returns>
    public MessageBuilder<TEvent> UsePayloadLoader<TPayload>(Func<IServiceProvider, TenantKey, IPayloadLoader<TEvent, TPayload>> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _registration.TryAddLoader(typeof(TPayload), loader: null);
        return AddPayloadLoader(factory);
    }

    /// <summary>
    /// Registers the payload loader of one payload type apart from the channels, and the channel registrations that use
    /// that payload type (D136). The loader is a tenant service with its logging wrapper. In one DI scope, the composers of
    /// these channel registrations get the same loader instance (D135).
    /// </summary>
    /// <typeparam name="TPayload">The type of the template payload.</typeparam>
    /// <typeparam name="TLoader">The loader type, a tenant service.</typeparam>
    /// <param name="channels">The channel registrations of the payload type, for example <c>p =&gt; p.AsEmail("OrderShippedEmail")</c>.</param>
    /// <returns>This builder.</returns>
    public MessageBuilder<TEvent> WithPayload<TPayload, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TLoader>(Action<PayloadBuilder<TEvent, TPayload>> channels)
        where TLoader : class, IPayloadLoader<TEvent, TPayload>
    {
        ArgumentNullException.ThrowIfNull(channels);
        UsePayloadLoader<TPayload, TLoader>();
        channels(new PayloadBuilder<TEvent, TPayload>(this));
        return this;
    }

    /// <summary>
    /// Registers the payload loader of one payload type with a factory, for example for a test substitute, and the
    /// channel registrations that use that payload type (D136).
    /// </summary>
    /// <typeparam name="TPayload">The type of the template payload.</typeparam>
    /// <param name="loader">The factory of the loader of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <param name="channels">The channel registrations of the payload type.</param>
    /// <returns>This builder.</returns>
    public MessageBuilder<TEvent> WithPayload<TPayload>(
        Func<IServiceProvider, TenantKey, IPayloadLoader<TEvent, TPayload>> loader, Action<PayloadBuilder<TEvent, TPayload>> channels)
    {
        ArgumentNullException.ThrowIfNull(channels);
        UsePayloadLoader(loader);
        channels(new PayloadBuilder<TEvent, TPayload>(this));
        return this;
    }

    /// <summary>
    /// Registers the domain event as the payload of the channel registrations of <paramref name="channels"/>, with the
    /// internal loader <c>EventPayloadLoader</c> and <c>UsePayloadLoader</c> (D139). The loader gives the event of the
    /// received message for each route, as one instance. The receiver gets each property of the event, so select it only
    /// when each property is fit for each receiver. A <c>WithPayload</c> call with an own loader for the event type then
    /// fails the startup validation (D135).
    /// </summary>
    /// <param name="channels">The channel registrations of the event, for example <c>p =&gt; p.AsBroker("OrderShipped", 1, json)</c>.</param>
    /// <returns>This builder.</returns>
    public MessageBuilder<TEvent> WithEventPayload(Action<PayloadBuilder<TEvent, TEvent>> channels) =>
        WithPayload<TEvent, EventPayloadLoader<TEvent>>(channels);

    private MessageBuilder<TEvent> AddPayloadLoader<TPayload>(Func<IServiceProvider, TenantKey, IPayloadLoader<TEvent, TPayload>> factory)
    {
        TenantServices.Add(
            Services, _parent.Setup, ServiceLifetime.Scoped, factory,
            static (tenantServices, key, inner) => new PayloadLoaderLoggingWrapper<TEvent, TPayload>(
                inner, key, Loggers.For<PayloadLoaderLoggingWrapper<TEvent, TPayload>>(tenantServices),
                tenantServices.GetRequiredService<TimeProvider>()));
        return this;
    }

    /// <summary>
    /// Registers the message type on one channel (D96). The channel packages call it, after <c>AddChannelType</c>.
    /// The content type of the envelope is <c>{Channel}:{name}</c>.
    /// </summary>
    /// <typeparam name="TEnvelope">The type of the channel envelope.</typeparam>
    /// <typeparam name="TComposer">The composer of the channel, a tenant service.</typeparam>
    /// <param name="channel">The channel.</param>
    /// <param name="name">The name of the registration. It contains only ASCII letters, digits, and <c>_</c>, and starts with a letter.</param>
    /// <param name="version">The current content version of the envelope.</param>
    /// <param name="json">The JSON type information of the envelope.</param>
    /// <param name="retry">The default retry options of the channel, or null for the library defaults.</param>
    /// <param name="configure">The configuration of the old versions and the retry options of this registration.</param>
    /// <returns>This builder.</returns>
    public MessageBuilder<TEvent> AsChannel<TEnvelope, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TComposer>(
        ChannelId channel,
        string name,
        int version,
        JsonTypeInfo<TEnvelope> json,
        Action<RetryOptions>? retry = null,
        Action<ChannelBuilder<TEnvelope>>? configure = null)
        where TEnvelope : class
        where TComposer : class, IEnvelopeComposer<TEvent, TEnvelope> =>
        AsChannel(
            channel, name, version, json,
            static (tenantServices, _) => ActivatorUtilities.CreateInstance<TComposer>(tenantServices),
            retry, configure);

    /// <summary>Registers the message type on one channel with a composer factory, for example for a test substitute.</summary>
    /// <typeparam name="TEnvelope">The type of the channel envelope.</typeparam>
    /// <param name="channel">The channel.</param>
    /// <param name="name">The name of the registration. It contains only ASCII letters, digits, and <c>_</c>, and starts with a letter.</param>
    /// <param name="version">The current content version of the envelope.</param>
    /// <param name="json">The JSON type information of the envelope.</param>
    /// <param name="composer">The factory of the composer of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <param name="retry">The default retry options of the channel, or null for the library defaults.</param>
    /// <param name="configure">The configuration of the old versions and the retry options of this registration.</param>
    /// <returns>This builder.</returns>
    public MessageBuilder<TEvent> AsChannel<TEnvelope>(
        ChannelId channel,
        string name,
        int version,
        JsonTypeInfo<TEnvelope> json,
        Func<IServiceProvider, TenantKey, IEnvelopeComposer<TEvent, TEnvelope>> composer,
        Action<RetryOptions>? retry = null,
        Action<ChannelBuilder<TEnvelope>>? configure = null)
        where TEnvelope : class
    {
        ArgumentNullException.ThrowIfNull(composer);
        var contentType = $"{channel.Name}:{IdentityNames.Validate(name, "A content type name", nameof(name))}";
        var channelBuilder = new ChannelBuilder<TEnvelope>(_parent.Setup, contentType);
        configure?.Invoke(channelBuilder);
        _parent.Setup.ContentTypes.Add(ContentTypeEntry.ForOutgoingMessage(contentType, version, json));
        TenantServices.Add(Services, _parent.Setup, ServiceLifetime.Scoped, composer);
        AddRetryOptions(channel, contentType, retry, channelBuilder.Retry);
        _registration.AddChannel(new ChannelRegistration<TEvent, TEnvelope>(channel, contentType, version, channelBuilder.Upgrades));
        return this;
    }

    private void AddRetryOptions(
        ChannelId channel, string contentType, Action<RetryOptions>? channelDefaults, Action<RetryOptions>? withRetry)
    {
        var options = Services.AddOptions<RetryOptions>(contentType);
        if (channelDefaults is not null)
        {
            options.Configure(channelDefaults);
        }

        options
            .BindConfiguration($"{_parent.SectionPathOf(RetryOptions.SectionKey)}:{channel.Name}")
            .BindConfiguration($"{_parent.SectionPathOf(RetryOptions.SectionKey)}:{contentType}");
        if (withRetry is not null)
        {
            options.Configure(withRetry);
        }

        options.ValidateOnStart();
        Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<RetryOptions>, RetryOptionsValidator>());
    }
}
