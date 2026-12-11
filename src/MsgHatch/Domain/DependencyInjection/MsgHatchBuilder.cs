using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Telemetry;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Domain.DependencyInjection;

/// <summary>
/// The fluent setup of MsgHatch (section 4.7). A method that selects an implementation starts with <c>Use</c>, and a
/// method that registers a message type starts with <c>Add</c> (D61). The builder records each selection of an
/// implementation (D62).
/// </summary>
public sealed partial class MsgHatchBuilder
{
    internal MsgHatchBuilder(IServiceCollection services, MsgHatchSetup setup)
    {
        Services = services;
        Setup = setup;
    }

    /// <summary>The service collection, for the setup methods of other packages.</summary>
    public IServiceCollection Services { get; }

    /// <summary>
    /// The root of all configuration sections of MsgHatch, which the first call of <c>AddMsgHatch</c> sets (D328), by
    /// default <see cref="MsgHatchOptions.DefaultSectionKey"/>.
    /// </summary>
    public string ConfigSectionPath => Setup.ConfigSectionPath;

    internal MsgHatchSetup Setup { get; }

    /// <summary>
    /// The path of a section under the root: <c>{ConfigSectionPath}:{sectionKey}</c>, for example <c>MsgHatch:Resend</c>
    /// (D329). A setup method binds its options from this path.
    /// </summary>
    /// <param name="sectionKey">The section key of an options class, for example <c>ResendOptions.SectionKey</c>.</param>
    /// <returns>The full path of the section.</returns>
    public string SectionPathOf(string sectionKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sectionKey);
        return Setup.SectionPathOf(sectionKey);
    }

    /// <summary>
    /// Registers a channel: its descriptor, the content type <c>Settings:{Channel}</c> of its settings type, and its
    /// settings validator (D77). A second call for the same channel id changes nothing.
    /// </summary>
    /// <typeparam name="TSettings">The settings type of the channel.</typeparam>
    /// <param name="descriptor">The descriptor of the channel.</param>
    /// <param name="settingsVersion">The version of the settings type.</param>
    /// <param name="settingsJson">The JSON type information of the settings type.</param>
    /// <param name="validator">The settings validator of the channel.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder AddChannelType<TSettings>(
        ChannelDescriptor<TSettings> descriptor, int settingsVersion, JsonTypeInfo<TSettings> settingsJson,
        IChannelSettingsValidator validator)
        where TSettings : ChannelSettings
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(validator);
        if (Setup.Channels.Exists(channel => channel.Id == descriptor.Id))
        {
            return this;
        }

        AddChannelOptions(descriptor.Id);

        Setup.ContentTypes.Add(
            ContentTypeRegistry.Entry($"Settings:{descriptor.Id.Name}", settingsVersion, descriptor.SettingsType, settingsJson));
        Setup.Channels.Add(descriptor);
        Services.AddSingleton(validator);
        return this;
    }

    /// <summary>Registers a route trace type with the content type <c>Trace:{name}</c> (D98).</summary>
    /// <typeparam name="TTrace">The trace type.</typeparam>
    /// <param name="name">The name. It contains only ASCII letters, digits, and <c>_</c>, and starts with a letter.</param>
    /// <param name="version">The version of the trace type.</param>
    /// <param name="json">The JSON type information of the trace type.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder AddTraceType<TTrace>(string name, int version, JsonTypeInfo<TTrace> json)
        where TTrace : RouteTrace
    {
        IdentityNames.Validate(name, "A trace type name", nameof(name));
        Setup.ContentTypes.Add(ContentTypeRegistry.Entry($"Trace:{name}", version, typeof(TTrace), json));
        return this;
    }

    /// <summary>
    /// Registers a tenant service of a package (D126): one instance for each <see cref="TenantKey"/>, and an unkeyed
    /// registration that gives the instance of <see cref="TenantKey.None"/>. The service provider of the factory gives
    /// the key and each tenant service of the same key. The channel and router packages call it.
    /// </summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <param name="lifetime">The lifetime of each instance.</param>
    /// <param name="factory">The factory of the service of one tenant key.</param>
    /// <param name="wrapWithLogging">The logging wrapper, which the builder adds only with <see cref="MsgHatchOptions.EnableLogging"/>.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder AddTenantService<TService>(
        ServiceLifetime lifetime,
        Func<IServiceProvider, TenantKey, TService> factory,
        Func<IServiceProvider, TenantKey, TService, TService>? wrapWithLogging = null)
        where TService : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        TenantServices.Add(Services, Setup, lifetime, factory, wrapWithLogging);
        return this;
    }

    /// <summary>
    /// Registers the default implementation of a tenant service of a package, as <see cref="AddTenantService{TService}"/>
    /// does, only when the service collection has no registration of <typeparamref name="TService"/> (D231). So a
    /// selection of <see cref="UseTenantService{TService}"/> wins in each order of the setup calls, and a second default
    /// adds nothing.
    /// </summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <param name="lifetime">The lifetime of each instance.</param>
    /// <param name="factory">The factory of the service of one tenant key.</param>
    /// <param name="wrapWithLogging">The logging wrapper, which the builder adds only with <see cref="MsgHatchOptions.EnableLogging"/>.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder AddDefaultTenantService<TService>(
        ServiceLifetime lifetime,
        Func<IServiceProvider, TenantKey, TService> factory,
        Func<IServiceProvider, TenantKey, TService, TService>? wrapWithLogging = null)
        where TService : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        if (!HasRegistrationOf(typeof(TService)))
        {
            TenantServices.Add(Services, Setup, lifetime, factory, wrapWithLogging);
        }

        return this;
    }

    /// <summary>
    /// Selects the implementation of a tenant service of a package (D62, D231). It removes each registration of
    /// <typeparamref name="TService"/>, for example a default of <see cref="AddDefaultTenantService{TService}"/>, and
    /// registers the factory as <see cref="AddTenantService{TService}"/> does. The setup check gives an error for two
    /// selections of one service type.
    /// </summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <param name="lifetime">The lifetime of each instance.</param>
    /// <param name="factory">The factory of the service of one tenant key.</param>
    /// <param name="wrapWithLogging">The logging wrapper, which the builder adds only with <see cref="MsgHatchOptions.EnableLogging"/>.</param>
    /// <param name="setupMethod">The setup method that selects the implementation, so that a second selection names it.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTenantService<TService>(
        ServiceLifetime lifetime,
        Func<IServiceProvider, TenantKey, TService> factory,
        Func<IServiceProvider, TenantKey, TService, TService>? wrapWithLogging,
        string setupMethod)
        where TService : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentException.ThrowIfNullOrWhiteSpace(setupMethod);
        Setup.Select(typeof(TService), setupMethod);
        RemoveRegistrationsOf(typeof(TService));
        TenantServices.Add(Services, Setup, lifetime, factory, wrapWithLogging);
        return this;
    }

    /// <summary>
    /// Adds a classifier of the exceptions of the client <typeparamref name="TClient"/>, as a singleton (D141). A client
    /// can have many classifiers, for example one for each Wolverine transport of the host. It asks them in the order of
    /// their registration, before its built-in mapping, and the first result that is not null wins. A second call with
    /// the same classifier type adds nothing.
    /// </summary>
    /// <typeparam name="TClient">The client that uses the classifier, for example <c>WolverineBrokerClient</c>.</typeparam>
    /// <typeparam name="TClassifier">The classifier type.</typeparam>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder AddExceptionClassifier<TClient, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TClassifier>()
        where TClassifier : class, IExceptionClassifier<TClient>
    {
        Services.TryAddEnumerable(ServiceDescriptor.Singleton<IExceptionClassifier<TClient>, TClassifier>());
        return this;
    }

    /// <summary>
    /// Selects the factory of the router of each message type with no router of its own, for example the factory of the
    /// subscription router (D99, D237, D245).
    /// </summary>
    /// <param name="factory">The factory, which makes the router of each event type.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseRouter(IOpenRouterFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Setup.Select(typeof(IMessageRouter<>), nameof(UseRouter));
        Setup.OpenRouterFactory = factory;
        return this;
    }

    /// <summary>Registers one message type.</summary>
    /// <typeparam name="TEvent">The type of the domain event.</typeparam>
    /// <param name="name">The message type name. It contains only ASCII letters, digits, and <c>_</c>, and starts with a letter.</param>
    /// <param name="version">The current content version of the domain event.</param>
    /// <param name="json">The JSON type information of the domain event.</param>
    /// <param name="configure">The configuration of the router, the old versions, and the channel registrations.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder AddMessage<TEvent>(
        string name, int version, JsonTypeInfo<TEvent> json, Action<MessageBuilder<TEvent>> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var registration = new MessageRegistration<TEvent>(new MessageType(name), version);
        Setup.ContentTypes.Add(ContentTypeEntry.ForReceivedMessage(name, version, json));
        Setup.Messages.Add(registration);
        Services.AddSingleton(registration);
        TenantServices.Add<IMessageRouter<TEvent>>(
            Services, Setup, ServiceLifetime.Scoped,
            (tenantServices, key) => registration.CreateRouter(tenantServices, key, Setup.OpenRouterFactory),
            static (tenantServices, key, inner) => new MessageRouterLoggingWrapper<TEvent>(
                inner, key, Loggers.For<MessageRouterLoggingWrapper<TEvent>>(tenantServices),
                tenantServices.GetRequiredService<TimeProvider>()));
        configure(new MessageBuilder<TEvent>(this, registration));
        return this;
    }

    /// <summary>
    /// Selects the in-memory stores, with their two parts and their logging wrappers, the in-memory registry settings
    /// store, and the in-memory tenant registry store (D391), for a host with no database (D119). They are not durable.
    /// </summary>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseInMemoryStores()
    {
        Services.TryAddSingleton<InMemoryInboxStore>();
        Services.TryAddSingleton<InMemoryOutboxStore>();
        Services.TryAddSingleton<InMemoryRegistrySettingsStore>();
        Services.TryAddSingleton<InMemoryTenantRegistryStore>();
        UseRegistrySettingsStore(
            static services => services.GetRequiredService<InMemoryRegistrySettingsStore>(), nameof(UseInMemoryStores));
        UseTenantRegistryStore(
            static services => services.GetRequiredService<InMemoryTenantRegistryStore>(), nameof(UseInMemoryStores));
        AddInboxStore(
            ServiceLifetime.Singleton, static (tenantServices, key) => tenantServices.GetRequiredService<InMemoryInboxStore>().For(key),
            nameof(UseInMemoryStores));
        AddInboxDispatchStore(static services => services.GetRequiredService<InMemoryInboxStore>(), nameof(UseInMemoryStores));
        AddOutboxStore(
            static (tenantServices, key) => tenantServices.GetRequiredService<InMemoryOutboxStore>().For(key),
            nameof(UseInMemoryStores));
        return AddOutboxDispatchStore(
            static services => services.GetRequiredService<InMemoryOutboxStore>(), nameof(UseInMemoryStores));
    }

    /// <summary>
    /// Selects the stored registry as <see cref="IMessageRegistry"/> and <see cref="IRegistryWriter"/> (D118, section
    /// 4.20): the registrations of the code with the entries of the registered <see cref="IRegistrySettingsStore"/> on
    /// top. The writer has its logging wrapper. The options bind from the section <c>Registry</c> under the root of
    /// <c>AddMsgHatch</c>, by default <c>MsgHatch:Registry</c>.
    /// </summary>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseStoredRegistry()
    {
        Setup.Select(typeof(IRegistryWriter), nameof(UseStoredRegistry));
        Services.AddOptions<RegistryOptions>().BindConfiguration(SectionPathOf(RegistryOptions.SectionKey)).ValidateOnStart();
        Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<RegistryOptions>, RegistryOptionsValidator>());
        Services.TryAddSingleton(services => new StoredRegistry(
            new InMemoryMessageRegistry(Setup.Channels, Setup.Messages.Select(static message => message.Descriptor)),
            services.GetRequiredService<IRegistrySettingsStore>(), services.GetRequiredService<IOptions<RegistryOptions>>(),
            services.GetRequiredService<TimeProvider>(), Loggers.For<StoredRegistry>(services)));
        Services.Replace(ServiceDescriptor.Singleton<IMessageRegistry>(static services => services.GetRequiredService<StoredRegistry>()));
        Services.AddSingleton(static services => Loggers.Wrap<IRegistryWriter>(
            services, services.GetRequiredService<StoredRegistry>(),
            static (services, inner) => new RegistryWriterLoggingWrapper(
                inner, Loggers.For<RegistryWriterLoggingWrapper>(services), services.GetRequiredService<TimeProvider>())));
        return this;
    }

    /// <summary>
    /// Selects the implementation of <see cref="IRegistryQueries"/>, for example an HTTP client, in place of the in-process
    /// default of <c>AddMsgHatch</c>, as a scoped tenant service with its logging wrapper (D231, D244, D269). The order of
    /// the calls does not matter. A second selection gives a setup error.
    /// </summary>
    /// <param name="factory">The factory of the queries of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <param name="setupMethod">The setup method of a package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseRegistryQueries(Func<IServiceProvider, TenantKey, IRegistryQueries> factory, string? setupMethod = null) =>
        UseTenantService(ServiceLifetime.Scoped, factory, RegistryQueriesLoggingWrapper.Wrap, setupMethod ?? nameof(UseRegistryQueries));

    /// <summary>
    /// Selects the implementation of <see cref="IRegistryCommands"/>, for example an HTTP client, in place of the in-process
    /// default of <c>AddMsgHatch</c>, as a scoped tenant service with its logging wrapper (D231, D244, D283). The order of
    /// the calls does not matter. A second selection gives a setup error.
    /// </summary>
    /// <param name="factory">The factory of the commands of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <param name="setupMethod">The setup method of a package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseRegistryCommands(Func<IServiceProvider, TenantKey, IRegistryCommands> factory, string? setupMethod = null) =>
        UseTenantService(ServiceLifetime.Scoped, factory, RegistryCommandsLoggingWrapper.Wrap, setupMethod ?? nameof(UseRegistryCommands));

    /// <summary>
    /// Selects the implementation of <see cref="IDeliveryQueries"/>, for example an HTTP client, in place of the in-process
    /// default of <c>AddMsgHatch</c>, as a scoped tenant service with its logging wrapper (D231, D244, D289). The order of
    /// the calls does not matter. A second selection gives a setup error.
    /// </summary>
    /// <param name="factory">The factory of the queries of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <param name="setupMethod">The setup method of a package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseDeliveryQueries(Func<IServiceProvider, TenantKey, IDeliveryQueries> factory, string? setupMethod = null) =>
        UseTenantService(ServiceLifetime.Scoped, factory, DeliveryQueriesLoggingWrapper.Wrap, setupMethod ?? nameof(UseDeliveryQueries));

    /// <summary>
    /// Selects the implementation of <see cref="IDeliveryCommands"/>, for example an HTTP client, in place of the in-process
    /// default of <c>AddMsgHatch</c>, as a scoped tenant service with its logging wrapper (D231, D244, D289). The order of
    /// the calls does not matter. A second selection gives a setup error.
    /// </summary>
    /// <param name="factory">The factory of the commands of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <param name="setupMethod">The setup method of a package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseDeliveryCommands(Func<IServiceProvider, TenantKey, IDeliveryCommands> factory, string? setupMethod = null) =>
        UseTenantService(ServiceLifetime.Scoped, factory, DeliveryCommandsLoggingWrapper.Wrap, setupMethod ?? nameof(UseDeliveryCommands));

    /// <summary>
    /// Selects the implementation of <see cref="ITenantQueries"/>, for example an HTTP client, in place of the in-process
    /// default of <c>AddMsgHatch</c>, as a scoped tenant service with its logging wrapper (D231, D394). The order of the calls
    /// does not matter. A second selection gives a setup error.
    /// </summary>
    /// <param name="factory">The factory of the queries of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <param name="setupMethod">The setup method of a package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTenantQueries(Func<IServiceProvider, TenantKey, ITenantQueries> factory, string? setupMethod = null) =>
        UseTenantService(ServiceLifetime.Scoped, factory, TenantQueriesLoggingWrapper.Wrap, setupMethod ?? nameof(UseTenantQueries));

    /// <summary>
    /// Selects the implementation of <see cref="ITenantCommands"/>, for example an HTTP client, in place of the in-process
    /// default of <c>AddMsgHatch</c>, as a scoped tenant service with its logging wrapper (D231, D394). The order of the calls
    /// does not matter. A second selection gives a setup error.
    /// </summary>
    /// <param name="factory">The factory of the commands of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <param name="setupMethod">The setup method of a package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTenantCommands(Func<IServiceProvider, TenantKey, ITenantCommands> factory, string? setupMethod = null) =>
        UseTenantService(ServiceLifetime.Scoped, factory, TenantCommandsLoggingWrapper.Wrap, setupMethod ?? nameof(UseTenantCommands));

    /// <summary>
    /// Turns on the traffic monitoring (D343): the traffic wrappers of the inbox and the outbox dispatch stores count each
    /// processed event, each failed try of an event, and each recorded try of an outgoing message, outside the logging
    /// wrappers, in each order of the setup calls. It registers <see cref="ITrafficMonitor"/>, which the host runs in its
    /// worker, the default <see cref="ITrafficScopeResolver"/> when the host has none (D345), and the monitor as the
    /// in-process <see cref="ITrafficQueries"/> (D344). The options bind from the section <c>Traffic</c> under the root of
    /// <c>AddMsgHatch</c>, by default <c>MsgHatch:Traffic</c>. A second call adds nothing.
    /// </summary>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTrafficMonitoring()
    {
        if (HasRegistrationOf(typeof(TrafficCounter)))
        {
            return this;
        }

        Services.AddOptions<TrafficOptions>().BindConfiguration(SectionPathOf(TrafficOptions.SectionKey)).ValidateOnStart();
        Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TrafficOptions>, TrafficOptionsValidator>());
        Services.AddSingleton(static services => new TrafficCounter(services.GetRequiredService<TimeProvider>(), Loggers.For<TrafficCounter>(services)));
        Services.TryAddSingleton<ITrafficScopeResolver>(static _ => new CompanyTargetScopeResolver());
        Services.AddSingleton(static services => new TrafficMonitor(
            services.GetRequiredService<TrafficCounter>(), services.GetRequiredService<ITrafficScopeResolver>(),
            services.GetRequiredService<IOptions<TrafficOptions>>(), services.GetRequiredService<TimeProvider>(),
            Loggers.For<TrafficMonitor>(services)));
        Services.AddSingleton<ITrafficMonitor>(static services => services.GetRequiredService<TrafficMonitor>());
        return this;
    }

    /// <summary>
    /// Selects the implementation of <see cref="ITrafficQueries"/>, for example the client of a traffic hub, in place of the
    /// in-process default of <c>AddMsgHatch</c>, as a singleton tenant service with its logging wrapper (D231, D344). The
    /// order of the calls does not matter. A second selection gives a setup error.
    /// </summary>
    /// <param name="factory">The factory of the queries of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <param name="setupMethod">The setup method of a package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTrafficQueries(Func<IServiceProvider, TenantKey, ITrafficQueries> factory, string? setupMethod = null) =>
        UseTenantService(ServiceLifetime.Singleton, factory, TrafficQueriesLoggingWrapper.Wrap, setupMethod ?? nameof(UseTrafficQueries));

    /// <summary>
    /// Registers the registry settings store as a singleton, with its logging wrapper (section 4.20). The storage
    /// packages call it. The settings belong to the whole system, so the store is not a tenant service (D114).
    /// </summary>
    /// <typeparam name="TStore">The store type.</typeparam>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseRegistrySettingsStore<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore>()
        where TStore : class, IRegistrySettingsStore =>
        UseRegistrySettingsStore(static services => ActivatorUtilities.CreateInstance<TStore>(services));

    /// <summary>Registers the registry settings store with a factory, for example for a test substitute.</summary>
    /// <param name="factory">The factory of the store.</param>
    /// <param name="setupMethod">The setup method of a storage package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseRegistrySettingsStore(Func<IServiceProvider, IRegistrySettingsStore> factory, string? setupMethod = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Setup.Select(typeof(IRegistrySettingsStore), setupMethod ?? nameof(UseRegistrySettingsStore));
        Services.AddSingleton(services => Loggers.Wrap(
            services, factory(services),
            static (services, inner) => new RegistrySettingsStoreLoggingWrapper(
                inner, Loggers.For<RegistrySettingsStoreLoggingWrapper>(services), services.GetRequiredService<TimeProvider>())));
        return this;
    }

    /// <summary>
    /// Registers the tenant registry store as a singleton, with its logging wrapper (D391). The storage packages call it.
    /// The tenants belong to the whole system, so the store is not a tenant service (D114).
    /// </summary>
    /// <typeparam name="TStore">The store type.</typeparam>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTenantRegistryStore<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore>()
        where TStore : class, ITenantRegistryStore =>
        UseTenantRegistryStore(static services => ActivatorUtilities.CreateInstance<TStore>(services));

    /// <summary>Registers the tenant registry store with a factory, for example for a test substitute (D391).</summary>
    /// <param name="factory">The factory of the store.</param>
    /// <param name="setupMethod">The setup method of a storage package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTenantRegistryStore(Func<IServiceProvider, ITenantRegistryStore> factory, string? setupMethod = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Setup.Select(typeof(ITenantRegistryStore), setupMethod ?? nameof(UseTenantRegistryStore));
        Services.AddSingleton(services => Loggers.Wrap(
            services, CachingOf(services, factory(services)),
            static (services, inner) => new TenantRegistryStoreLoggingWrapper(
                inner, Loggers.For<TenantRegistryStoreLoggingWrapper>(services), services.GetRequiredService<TimeProvider>())));
        return this;
    }

    /// <summary>Registers an inbox tenant store as a tenant service, with its logging wrapper (D127).</summary>
    /// <typeparam name="TStore">The store type. A constructor parameter of type <see cref="TenantKey"/> gets the key.</typeparam>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseInboxStore<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore>()
        where TStore : class, IInboxStore =>
        UseInboxStore(static (tenantServices, _) => ActivatorUtilities.CreateInstance<TStore>(tenantServices));

    /// <summary>
    /// Registers an inbox tenant store with a factory, for example for a test substitute, with its logging wrapper (D127).
    /// A storage package selects <see cref="ServiceLifetime.Scoped"/> for a store that adds to a scoped service of the
    /// host, for example the context of the host with the inbox in the transaction of the host (D332). The other stores
    /// stay singletons (D130).
    /// </summary>
    /// <param name="factory">The factory of the store of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <param name="setupMethod">The setup method of a storage package that calls this method, so that a second selection names it (D62).</param>
    /// <param name="lifetime">The lifetime of the store of one tenant key, by default <see cref="ServiceLifetime.Singleton"/>.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseInboxStore(
        Func<IServiceProvider, TenantKey, IInboxStore> factory, string? setupMethod = null, ServiceLifetime lifetime = ServiceLifetime.Singleton) =>
        AddInboxStore(lifetime, factory, setupMethod ?? nameof(UseInboxStore));

    /// <summary>
    /// Registers the inbox dispatch store as a singleton, with its logging wrapper (D127, D130), as the service of each
    /// role of the inbox: <see cref="IInboxDispatchStore"/> and <see cref="IInboxHousekeepingStore"/> give the same
    /// instance (D551).
    /// </summary>
    /// <typeparam name="TStore">The store type, with each role of the inbox.</typeparam>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseInboxDispatchStore<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore>()
        where TStore : class, IInboxDispatchStore, IInboxHousekeepingStore, IStoreHealthCheck =>
        UseInboxDispatchStore(static services => ActivatorUtilities.CreateInstance<TStore>(services));

    /// <summary>
    /// Registers the inbox dispatch store with a factory, for example for a test substitute. The store of the factory must
    /// also implement <see cref="IInboxHousekeepingStore"/> and <see cref="IStoreHealthCheck"/>, else the first resolve
    /// throws <see cref="InvalidOperationException"/> that names the missing roles (D551).
    /// </summary>
    /// <param name="factory">The factory of the store.</param>
    /// <param name="setupMethod">The setup method of a storage package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseInboxDispatchStore(Func<IServiceProvider, IInboxDispatchStore> factory, string? setupMethod = null) =>
        AddInboxDispatchStore(factory, setupMethod ?? nameof(UseInboxDispatchStore));

    /// <summary>Registers an outbox tenant store as a tenant service, with its logging wrapper (D127).</summary>
    /// <typeparam name="TStore">The store type. A constructor parameter of type <see cref="TenantKey"/> gets the key.</typeparam>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseOutboxStore<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore>()
        where TStore : class, IOutboxStore =>
        UseOutboxStore(static (tenantServices, _) => ActivatorUtilities.CreateInstance<TStore>(tenantServices));

    /// <summary>Registers an outbox tenant store with a factory, for example for a test substitute.</summary>
    /// <param name="factory">The factory of the store of one tenant key. Its service provider gives the tenant services of that key.</param>
    /// <param name="setupMethod">The setup method of a storage package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseOutboxStore(Func<IServiceProvider, TenantKey, IOutboxStore> factory, string? setupMethod = null) =>
        AddOutboxStore(factory, setupMethod ?? nameof(UseOutboxStore));

    /// <summary>
    /// Registers the outbox dispatch store as a singleton, with its logging wrapper (D127, D130), as the service of each
    /// role of the outbox: <see cref="IOutboxDispatchStore"/>, <see cref="IOutboxHousekeepingStore"/>, and
    /// <see cref="IChannelStateStore"/> give the same instance (D551).
    /// </summary>
    /// <typeparam name="TStore">The store type, with each role of the outbox.</typeparam>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseOutboxDispatchStore<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore>()
        where TStore : class, IOutboxDispatchStore, IOutboxHousekeepingStore, IChannelStateStore, IStoreHealthCheck =>
        UseOutboxDispatchStore(static services => ActivatorUtilities.CreateInstance<TStore>(services));

    /// <summary>
    /// Registers the outbox dispatch store with a factory, for example for a test substitute. The store of the factory
    /// must also implement <see cref="IOutboxHousekeepingStore"/>, <see cref="IChannelStateStore"/>, and
    /// <see cref="IStoreHealthCheck"/>, else the first resolve throws <see cref="InvalidOperationException"/> that names the
    /// missing roles (D551).
    /// </summary>
    /// <param name="factory">The factory of the store.</param>
    /// <param name="setupMethod">The setup method of a storage package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseOutboxDispatchStore(Func<IServiceProvider, IOutboxDispatchStore> factory, string? setupMethod = null) =>
        AddOutboxDispatchStore(factory, setupMethod ?? nameof(UseOutboxDispatchStore));

    /// <summary>
    /// Selects the tenant source of the host as a singleton, with its logging wrapper (D393). A storage for each tenant asks
    /// it for the tenants of the claims, and the management routes ask it for the tenant of a request (D370). With one shared
    /// storage, only the management routes ask it. A second selection of a tenant source gives a setup error (D62).
    /// </summary>
    /// <typeparam name="TTenantSource">The tenant source of the host.</typeparam>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTenantSource<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TTenantSource>()
        where TTenantSource : class, ITenantSource =>
        UseTenantSource(static services => ActivatorUtilities.CreateInstance<TTenantSource>(services));

    /// <summary>Selects the tenant source with a factory, for example for a test substitute (D393).</summary>
    /// <param name="factory">The factory of the tenant source.</param>
    /// <param name="setupMethod">The setup method that selects the source, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTenantSource(Func<IServiceProvider, ITenantSource> factory, string? setupMethod = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Setup.Select(typeof(ITenantSource), setupMethod ?? nameof(UseTenantSource));
        Services.AddSingleton(services => Loggers.Wrap(
            services, factory(services),
            static (services, inner) => new TenantSourceLoggingWrapper(
                inner, Loggers.For<TenantSourceLoggingWrapper>(services), services.GetRequiredService<TimeProvider>())));
        return this;
    }

    /// <summary>
    /// Selects the tenants of the configuration as the tenant source, with its logging wrapper (D392, D393). The options
    /// bind from the section <c>Tenants</c> under the root of <c>AddMsgHatch</c>, by default <c>MsgHatch:Tenants</c>. The
    /// source gives the ids in the order of the configuration, and reads a change of the configuration with no restart. A
    /// second selection of a tenant source gives a setup error (D62).
    /// </summary>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseConfiguredTenants()
    {
        Services.AddOptions<ConfiguredTenantOptions>().BindConfiguration(SectionPathOf(ConfiguredTenantOptions.SectionKey)).ValidateOnStart();
        Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ConfiguredTenantOptions>, ConfiguredTenantOptionsValidator>());
        return UseTenantSource(
            static services => new ConfiguredTenantSource(services.GetRequiredService<IOptionsMonitor<ConfiguredTenantOptions>>()),
            nameof(UseConfiguredTenants));
    }

    /// <summary>
    /// Selects the tenants of the registered <see cref="ITenantRegistryStore"/> as the tenant source, with its logging
    /// wrapper (D391, D393), and puts the store behind the caching wrapper of the tenant cache (D412). The cache keeps the
    /// list of the tenants for <see cref="TenantCacheOptions.Expiration"/>, in this process by default, or in the backend of
    /// <see cref="UseTenantCache(Func{IServiceProvider, ITenantCacheBackend}, Action{TenantCacheOptions}?, string?)"/>. A
    /// tenant that the list does not have makes a lookup in the store, so a new tenant counts at once, and a save or a
    /// delete through the store removes the list. The list has the ordinal order of the ids. The options bind from the
    /// section <c>TenantCache</c> under the root of <c>AddMsgHatch</c>, by default <c>MsgHatch:TenantCache</c>. With no
    /// tenant registry store, the startup validation fails. A second selection of a tenant source gives a setup error (D62).
    /// </summary>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseStoredTenants()
    {
        AddTenantCache(configure: null);
        return UseTenantSource(
            static services => new StoredTenantSource(services.GetRequiredService<ITenantRegistryStore>()),
            nameof(UseStoredTenants));
    }

    /// <summary>
    /// Selects the backend of the tenant cache (D412), and puts the tenant registry store behind the caching wrapper, also
    /// with no <see cref="UseStoredTenants"/>. So a host that only writes the tenants, for example the host of the admin
    /// API, removes the list of a shared cache after each change. A second selection gives a setup error (D62).
    /// </summary>
    /// <typeparam name="TBackend">The backend type.</typeparam>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTenantCache<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TBackend>(
        Action<TenantCacheOptions>? configure = null)
        where TBackend : class, ITenantCacheBackend =>
        UseTenantCache(static services => ActivatorUtilities.CreateInstance<TBackend>(services), configure);

    /// <summary>
    /// Selects the backend of the tenant cache with a factory, for example for a test substitute (D412). The cache packages
    /// call it. The options bind from the section <c>TenantCache</c> under the root of <c>AddMsgHatch</c>, by default
    /// <c>MsgHatch:TenantCache</c>, and a value from code wins.
    /// </summary>
    /// <param name="factory">The factory of the backend, a thread-safe singleton.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <param name="setupMethod">The setup method of a cache package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTenantCache(
        Func<IServiceProvider, ITenantCacheBackend> factory, Action<TenantCacheOptions>? configure = null, string? setupMethod = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Setup.Select(typeof(ITenantCacheBackend), setupMethod ?? nameof(UseTenantCache));
        RemoveRegistrationsOf(typeof(ITenantCacheBackend));
        Services.AddSingleton(factory);
        AddTenantCache(configure);
        return this;
    }

    /// <summary>
    /// Selects one storage for each tenant with the tenant source of the host (D125, D393), as
    /// <see cref="UseTenantSource{TTenantSource}"/> and the overload with no tenant source do together.
    /// </summary>
    /// <typeparam name="TTenantSource">The tenant source of the consumer.</typeparam>
    /// <param name="inbox">The inbox tenant store of one key.</param>
    /// <param name="inboxDispatch">The inbox dispatch store of the storage of one key, with each role of the inbox (D551). The composite keeps one instance for each key.</param>
    /// <param name="outbox">The outbox tenant store of one key.</param>
    /// <param name="outboxDispatch">The outbox dispatch store of the storage of one key, with each role of the outbox (D551). The composite keeps one instance for each key.</param>
    /// <param name="setupMethod">The setup method of a storage package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseStorageForEachTenant<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TTenantSource>(
        Func<IServiceProvider, TenantKey, IInboxStore> inbox,
        Func<IServiceProvider, TenantKey, IInboxDispatchStore> inboxDispatch,
        Func<IServiceProvider, TenantKey, IOutboxStore> outbox,
        Func<IServiceProvider, TenantKey, IOutboxDispatchStore> outboxDispatch,
        string? setupMethod = null)
        where TTenantSource : class, ITenantSource =>
        UseStorageForEachTenant(
            static services => ActivatorUtilities.CreateInstance<TTenantSource>(services), inbox, inboxDispatch, outbox, outboxDispatch,
            setupMethod);

    /// <summary>
    /// Selects one storage for each tenant with a factory of the tenant source, for example for a test substitute, as
    /// <see cref="UseTenantSource(Func{IServiceProvider, ITenantSource}, string?)"/> and the overload with no tenant source do
    /// together (D393).
    /// </summary>
    /// <param name="tenantSource">The factory of the tenant source.</param>
    /// <param name="inbox">The inbox tenant store of one key.</param>
    /// <param name="inboxDispatch">The inbox dispatch store of the storage of one key, with each role of the inbox (D551). The composite keeps one instance for each key.</param>
    /// <param name="outbox">The outbox tenant store of one key.</param>
    /// <param name="outboxDispatch">The outbox dispatch store of the storage of one key, with each role of the outbox (D551). The composite keeps one instance for each key.</param>
    /// <param name="setupMethod">The setup method of a storage package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseStorageForEachTenant(
        Func<IServiceProvider, ITenantSource> tenantSource,
        Func<IServiceProvider, TenantKey, IInboxStore> inbox,
        Func<IServiceProvider, TenantKey, IInboxDispatchStore> inboxDispatch,
        Func<IServiceProvider, TenantKey, IOutboxStore> outbox,
        Func<IServiceProvider, TenantKey, IOutboxDispatchStore> outboxDispatch,
        string? setupMethod = null)
    {
        ArgumentNullException.ThrowIfNull(tenantSource);
        var method = setupMethod ?? nameof(UseStorageForEachTenant);
        return UseTenantSource(tenantSource, method).UseStorageForEachTenant(inbox, inboxDispatch, outbox, outboxDispatch, method);
    }

    /// <summary>
    /// Selects one storage for each tenant (D125, section 4.5) with the tenant source that
    /// <see cref="UseTenantSource{TTenantSource}"/> or another tenant source method selects (D393). It registers the tenant
    /// stores of each key from the functions, and <see cref="TenantInboxDispatchStore"/> and
    /// <see cref="TenantOutboxDispatchStore"/> as the dispatch stores, each with its logging wrapper. With no selected tenant
    /// source, the startup validation fails. The storage packages call it.
    /// </summary>
    /// <param name="inbox">The inbox tenant store of one key.</param>
    /// <param name="inboxDispatch">The inbox dispatch store of the storage of one key, with each role of the inbox (D551). The composite keeps one instance for each key.</param>
    /// <param name="outbox">The outbox tenant store of one key.</param>
    /// <param name="outboxDispatch">The outbox dispatch store of the storage of one key, with each role of the outbox (D551). The composite keeps one instance for each key.</param>
    /// <param name="setupMethod">The setup method of a storage package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseStorageForEachTenant(
        Func<IServiceProvider, TenantKey, IInboxStore> inbox,
        Func<IServiceProvider, TenantKey, IInboxDispatchStore> inboxDispatch,
        Func<IServiceProvider, TenantKey, IOutboxStore> outbox,
        Func<IServiceProvider, TenantKey, IOutboxDispatchStore> outboxDispatch,
        string? setupMethod = null)
    {
        ArgumentNullException.ThrowIfNull(inbox);
        ArgumentNullException.ThrowIfNull(inboxDispatch);
        ArgumentNullException.ThrowIfNull(outbox);
        ArgumentNullException.ThrowIfNull(outboxDispatch);
        var method = setupMethod ?? nameof(UseStorageForEachTenant);
        Setup.StorageForEachTenantMethod = method;
        Services.AddSingleton(services => new TenantInboxDispatchStore(
            services.GetRequiredService<ITenantSource>(), key => StoreRoles.RequireEachInboxRole(inboxDispatch(services, key)),
            MaxPollIntervalOf<InboxOptions>(services, OptionNames.Inbox), Loggers.For<TenantInboxDispatchStore>(services)));
        Services.AddSingleton(services => new TenantOutboxDispatchStore(
            services.GetRequiredService<ITenantSource>(), key => StoreRoles.RequireEachOutboxRole(outboxDispatch(services, key)),
            MaxPollIntervalOf<OutboxOptions>(services, OptionNames.Outbox), Loggers.For<TenantOutboxDispatchStore>(services)));
        AddInboxStore(
            ServiceLifetime.Singleton,
            (tenantServices, key) => tenantServices.GetRequiredService<TenantInboxDispatchStore>().TellingNewMessages(inbox(tenantServices, key), key),
            method);
        AddInboxDispatchStore(static services => services.GetRequiredService<TenantInboxDispatchStore>(), method);
        AddOutboxStore(
            (tenantServices, key) => tenantServices.GetRequiredService<TenantOutboxDispatchStore>().TellingNewMessages(outbox(tenantServices, key), key),
            method);
        return AddOutboxDispatchStore(static services => services.GetRequiredService<TenantOutboxDispatchStore>(), method);
    }

    /// <summary>
    /// Registers the transport of one channel as a singleton, with its logging wrapper (D129). The host is then a
    /// publisher of that channel (D101). The channel packages call it.
    /// </summary>
    /// <typeparam name="TTransport">The transport type.</typeparam>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTransport<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TTransport>()
        where TTransport : class, ITransport =>
        UseTransport(static services => ActivatorUtilities.CreateInstance<TTransport>(services));

    /// <summary>Registers the transport of one channel with a factory, for example for a test substitute.</summary>
    /// <param name="factory">The factory of the transport.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseTransport(Func<IServiceProvider, ITransport> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Services.AddSingleton(services => Loggers.Wrap(
            services, factory(services),
            static (services, inner) => new TransportLoggingWrapper(
                inner, Loggers.For<TransportLoggingWrapper>(services), services.GetRequiredService<TimeProvider>())));
        return this;
    }

    /// <summary>
    /// Selects another dispatch signal, for example one between processes (D102). The default is
    /// <see cref="InProcessDispatchSignal"/>. A signal package calls it.
    /// </summary>
    /// <typeparam name="TSignal">The signal type.</typeparam>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseDispatchSignal<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TSignal>()
        where TSignal : class, IDispatchSignal =>
        UseDispatchSignal(static services => ActivatorUtilities.CreateInstance<TSignal>(services));

    /// <summary>Selects another dispatch signal with a factory, for example for a test substitute.</summary>
    /// <param name="factory">The factory of the signal.</param>
    /// <param name="setupMethod">The setup method of a signal package that calls this method, so that a second selection names it (D62).</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder UseDispatchSignal(Func<IServiceProvider, IDispatchSignal> factory, string? setupMethod = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Setup.Select(typeof(IDispatchSignal), setupMethod ?? nameof(UseDispatchSignal));
        Services.AddSingleton(factory);
        return this;
    }

    /// <summary>
    /// Changes the dispatch options of the inbox processor. A value from code wins over the section <c>Dispatch:Inbox</c>
    /// under the root of <c>AddMsgHatch</c>, by default <c>MsgHatch:Dispatch:Inbox</c>.
    /// </summary>
    /// <param name="configure">The change of the options.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder ConfigureInboxDispatch(Action<InboxOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        Services.Configure(OptionNames.Inbox, configure);
        return this;
    }

    /// <summary>
    /// Changes the dispatch options of the outbox dispatcher. A value from code wins over the section
    /// <c>Dispatch:Outbox</c> under the root of <c>AddMsgHatch</c>, by default <c>MsgHatch:Dispatch:Outbox</c>.
    /// </summary>
    /// <param name="configure">The change of the options.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder ConfigureOutboxDispatch(Action<OutboxOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        Services.Configure(OptionNames.Outbox, configure);
        return this;
    }

    /// <summary>
    /// Changes the telemetry options, for example the trace mode of the inbox span (D452, D453). A value from code wins
    /// over the section <c>Telemetry</c> under the root of <c>AddMsgHatch</c>, by default <c>MsgHatch:Telemetry</c>.
    /// </summary>
    /// <param name="configure">The change of the options.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder ConfigureTelemetry(Action<TelemetryOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        Services.Configure(configure);
        return this;
    }

    /// <summary>
    /// Changes the error threshold and the check interval of the down state of one channel (D86). A value from code
    /// wins over the section <c>ChannelDown:{Channel}</c> under the root of <c>AddMsgHatch</c>, by default
    /// <c>MsgHatch:ChannelDown:{Channel}</c>.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="configure">The change of the options.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder ConfigureChannelDown(ChannelId channel, Action<ChannelDownOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        AddChannelOptions(channel);
        Services.Configure(channel.Name, configure);
        return this;
    }

    /// <summary>
    /// Changes the test delivery of one channel (D83). A value from code wins over the section
    /// <c>TestDelivery:{Channel}</c> under the root of <c>AddMsgHatch</c>, by default <c>MsgHatch:TestDelivery:{Channel}</c>.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="configure">The change of the options.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder ConfigureTestDelivery(ChannelId channel, Action<TestDeliveryOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        AddChannelOptions(channel);
        Services.Configure(channel.Name, configure);
        return this;
    }

    /// <summary>
    /// Applies a value in code to an options class that two setup methods share, for example the options of a core
    /// data package and of its subscription data package (D59, D150). The value wins over each <c>BindConfiguration</c>
    /// of the options, in each order of the setup calls. A second setup method with a value in code for the same
    /// options class fails the startup validation, and the message names both methods (D62). The storage packages call it.
    /// </summary>
    /// <typeparam name="TOptions">The shared options class.</typeparam>
    /// <param name="setupMethod">The setup method that gives the value, for example <c>UseSqliteStores</c>.</param>
    /// <param name="configure">The value in code.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder ConfigureSharedOptions<TOptions>(string setupMethod, Action<TOptions> configure)
        where TOptions : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(setupMethod);
        ArgumentNullException.ThrowIfNull(configure);
        Setup.SharedOptionsValues.Add(new ImplementationSelection(typeof(TOptions), setupMethod));
        Services.PostConfigure(configure);
        return this;
    }

    /// <summary>The store behind the caching wrapper when a setup method turns on the tenant cache, or the store alone (D412).</summary>
    private ITenantRegistryStore CachingOf(IServiceProvider services, ITenantRegistryStore store) =>
        Setup.CachesTenants ? new TenantRegistryStoreCachingWrapper(store, services.GetRequiredService<TenantCache>()) : store;

    /// <summary>
    /// Registers the options, the default backend in this process, and the cache of the tenant cache (D412), at the first
    /// call only. A value in code applies at each call with <c>PostConfigure</c>, so it wins over the configuration in each
    /// order of the calls (D558). A backend of
    /// <see cref="UseTenantCache(Func{IServiceProvider, ITenantCacheBackend}, Action{TenantCacheOptions}?, string?)"/> wins in
    /// each order of the calls.
    /// </summary>
    private void AddTenantCache(Action<TenantCacheOptions>? configure)
    {
        if (configure is not null)
        {
            Services.PostConfigure(configure);
        }

        if (Setup.TenantCacheAdded)
        {
            return;
        }

        Setup.TenantCacheAdded = true;
        Services.AddOptions<TenantCacheOptions>().BindConfiguration(SectionPathOf(TenantCacheOptions.SectionKey)).ValidateOnStart();
        Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TenantCacheOptions>, TenantCacheOptionsValidator>());
        Services.TryAddSingleton<ITenantCacheBackend>(static services => new InMemoryTenantCacheBackend(services.GetRequiredService<TimeProvider>()));
        Services.TryAddSingleton(static services => new TenantCache(
            services.GetRequiredService<ITenantCacheBackend>(), services.GetRequiredService<IOptions<TenantCacheOptions>>(),
            Loggers.For<TenantCache>(services)));
        Services.TryAddSingleton<ITenantCache>(static services => services.GetRequiredService<TenantCache>());
    }

    private bool HasRegistrationOf(Type service) => Services.Any(descriptor => descriptor.ServiceType == service);

    private void RemoveRegistrationsOf(Type service)
    {
        for (var index = Services.Count - 1; index >= 0; index--)
        {
            if (Services[index].ServiceType == service)
            {
                Services.RemoveAt(index);
            }
        }
    }

    private void AddChannelOptions(ChannelId channel)
    {
        if (!Setup.ChannelsWithOptions.Add(channel))
        {
            return;
        }

        Services.AddOptions<ChannelDownOptions>(channel.Name)
            .BindConfiguration($"{SectionPathOf(ChannelDownOptions.SectionKey)}:{channel.Name}")
            .ValidateOnStart();
        Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ChannelDownOptions>, ChannelDownOptionsValidator>());
        Services.AddOptions<TestDeliveryOptions>(channel.Name)
            .BindConfiguration($"{SectionPathOf(TestDeliveryOptions.SectionKey)}:{channel.Name}")
            .ValidateOnStart();
        Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TestDeliveryOptions>, TestDeliveryOptionsValidator>());
    }

    private MsgHatchBuilder AddInboxStore(ServiceLifetime lifetime, Func<IServiceProvider, TenantKey, IInboxStore> factory, string setupMethod)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Setup.Select(typeof(IInboxStore), setupMethod);
        TenantServices.Add(
            Services, Setup, lifetime, factory,
            static (tenantServices, key, inner) => new InboxStoreLoggingWrapper(
                inner, key, Loggers.For<InboxStoreLoggingWrapper>(tenantServices),
                tenantServices.GetRequiredService<TimeProvider>()));
        return this;
    }

    private MsgHatchBuilder AddInboxDispatchStore(Func<IServiceProvider, IInboxDispatchStore> factory, string setupMethod)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Setup.Select(typeof(IInboxDispatchStore), setupMethod);
        Services.AddSingleton(services => TrafficStores.Wrap(services, Loggers.Wrap(
            services, StoreRoles.RequireEachInboxRole(factory(services)),
            static (services, inner) => new InboxDispatchStoreLoggingWrapper(
                inner, Loggers.For<InboxDispatchStoreLoggingWrapper>(services), services.GetRequiredService<TimeProvider>()))));
        Services.TryAddSingleton(static services => (IInboxHousekeepingStore)services.GetRequiredService<IInboxDispatchStore>());
        return this;
    }

    private MsgHatchBuilder AddOutboxStore(Func<IServiceProvider, TenantKey, IOutboxStore> factory, string setupMethod)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Setup.Select(typeof(IOutboxStore), setupMethod);
        TenantServices.Add(
            Services, Setup, ServiceLifetime.Singleton, factory,
            static (tenantServices, key, inner) => new OutboxStoreLoggingWrapper(
                inner, key, Loggers.For<OutboxStoreLoggingWrapper>(tenantServices),
                tenantServices.GetRequiredService<TimeProvider>()));
        return this;
    }

    private MsgHatchBuilder AddOutboxDispatchStore(Func<IServiceProvider, IOutboxDispatchStore> factory, string setupMethod)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Setup.Select(typeof(IOutboxDispatchStore), setupMethod);
        Services.AddSingleton(services => TrafficStores.Wrap(services, Loggers.Wrap(
            services, StoreRoles.RequireEachOutboxRole(factory(services)),
            static (services, inner) => new OutboxDispatchStoreLoggingWrapper(
                inner, Loggers.For<OutboxDispatchStoreLoggingWrapper>(services), services.GetRequiredService<TimeProvider>()))));
        Services.TryAddSingleton(static services => (IOutboxHousekeepingStore)services.GetRequiredService<IOutboxDispatchStore>());
        Services.TryAddSingleton(static services => (IChannelStateStore)services.GetRequiredService<IOutboxDispatchStore>());
        return this;
    }

    private static TimeSpan MaxPollIntervalOf<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        IServiceProvider services, string dispatch)
        where TOptions : DispatchOptions =>
        services.GetRequiredService<IOptionsMonitor<TOptions>>().Get(dispatch).MaxPollInterval;
}
