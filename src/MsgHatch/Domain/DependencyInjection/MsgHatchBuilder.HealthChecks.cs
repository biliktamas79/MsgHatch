using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Health;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Domain.DependencyInjection;

/// <summary>The setup methods of the health checks (D432).</summary>
public sealed partial class MsgHatchBuilder
{
    /// <summary>
    /// Adds the dispatch check to the health checks of the host (D430, D436): whether each dispatch loop of the process runs
    /// its <c>RunAsync</c>. It calls <c>AddHealthChecks</c>. The options bind from the section <c>DispatchCheck</c> under the
    /// root of <c>AddMsgHatch</c>, by default <c>MsgHatch:DispatchCheck</c>, and a value from code wins in each order of
    /// the calls. A second call adds no second registration, and its change also applies.
    /// </summary>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder WithDispatchHealthCheck(Action<DispatchCheckOptions>? configure = null)
    {
        if (Setup.HealthChecks.TryAdd(nameof(WithDispatchHealthCheck), new HealthCheckSetup(nameof(WithDispatchHealthCheck), Store: null)))
        {
            Services.AddOptions<DispatchCheckOptions>().BindConfiguration(SectionPathOf(DispatchCheckOptions.SectionKey)).ValidateOnStart();
            Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<DispatchCheckOptions>, DispatchCheckOptionsValidator>());
            AddHealthCheckRegistration<DispatchCheckOptions>(Options.DefaultName, static (services, options) =>
            {
                var check = new DispatchHealthCheck(services.GetRequiredService<DispatchLoops>());
                return new HealthCheckRegistration(
                    options.Name, _ => check, options.FailureStatus, HealthCheckTags.Of(options.Tags, "msghatch-dispatch"), options.Timeout);
            });
        }

        ConfigureHealthCheck(Options.DefaultName, configure);
        return this;
    }

    /// <summary>
    /// Adds the inbox store check to the health checks of the host (D430, D431, D434): whether the inbox dispatch store
    /// answers, with its health check in each storage (D441). A successful claim of the inbox loop of the process within
    /// <c>TrafficWindow</c> gives <c>Healthy</c> with no store call. It calls <c>AddHealthChecks</c>. The options bind from
    /// the section <c>StoreCheck:Inbox</c> under the root of <c>AddMsgHatch</c>, by default <c>MsgHatch:StoreCheck:Inbox</c>,
    /// and a value from code wins in each order of the calls. A second call adds no second registration, and its change
    /// also applies. A host with no inbox dispatch store fails the startup validation.
    /// </summary>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder WithInboxStoreHealthCheck(Action<StoreCheckOptions>? configure = null) =>
        WithStoreHealthCheck(
            OptionNames.Inbox, nameof(WithInboxStoreHealthCheck), typeof(IInboxDispatchStore), "inbox", configure,
            static services => services.GetService<TenantInboxDispatchStore>() is { } tenants
                ? tenants.CheckEachStorageAsync
                : CheckOneStorage(((IStoreHealthCheck)services.GetRequiredService<IInboxDispatchStore>()).CheckHealthAsync));

    /// <summary>
    /// Adds the outbox store check to the health checks of the host (D430, D431, D434): whether the outbox dispatch store
    /// answers, with its health check in each storage (D441). A successful claim of an outbox loop of the process within
    /// <c>TrafficWindow</c> gives <c>Healthy</c> with no store call. It calls <c>AddHealthChecks</c>. The options bind from
    /// the section <c>StoreCheck:Outbox</c> under the root of <c>AddMsgHatch</c>, by default
    /// <c>MsgHatch:StoreCheck:Outbox</c>, and a value from code wins in each order of the calls. A second call adds no second
    /// registration, and its change also applies. A host with no outbox dispatch store fails the startup validation.
    /// </summary>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder WithOutboxStoreHealthCheck(Action<StoreCheckOptions>? configure = null) =>
        WithStoreHealthCheck(
            OptionNames.Outbox, nameof(WithOutboxStoreHealthCheck), typeof(IOutboxDispatchStore), "outbox", configure,
            static services => services.GetService<TenantOutboxDispatchStore>() is { } tenants
                ? tenants.CheckEachStorageAsync
                : CheckOneStorage(((IStoreHealthCheck)services.GetRequiredService<IOutboxDispatchStore>()).CheckHealthAsync));

    /// <summary>
    /// Adds the outbox backlog check to the health checks of the host (D430, D431, D434): whether a due message of a channel
    /// waits longer than <c>StuckAfter</c>. One count of the pending messages of all tenants serves the runs of
    /// <c>CacheDuration</c>, and a run after it starts one count and gives the last counts with no wait. The registration
    /// has the failure status <c>Degraded</c>, because the check shows no store error (D435). It calls
    /// <c>AddHealthChecks</c>. The options bind from the section <c>BacklogCheck</c> under the root of <c>AddMsgHatch</c>, by
    /// default <c>MsgHatch:BacklogCheck</c>, and a value from code wins in each order of the calls. A second call adds no
    /// second registration, and its change also applies. A host with no outbox dispatch store fails the startup validation.
    /// </summary>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder WithOutboxBacklogHealthCheck(Action<BacklogCheckOptions>? configure = null)
    {
        if (Setup.HealthChecks.TryAdd(
            nameof(WithOutboxBacklogHealthCheck), new HealthCheckSetup(nameof(WithOutboxBacklogHealthCheck), typeof(IOutboxDispatchStore))))
        {
            Services.AddOptions<BacklogCheckOptions>().BindConfiguration(SectionPathOf(BacklogCheckOptions.SectionKey)).ValidateOnStart();
            Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<BacklogCheckOptions>, BacklogCheckOptionsValidator>());
            AddHealthCheckRegistration<BacklogCheckOptions>(Options.DefaultName, static (services, options) =>
            {
                var check = new BacklogHealthCheck(
                    services.GetRequiredService<IChannelStateStore>(), options, services.GetRequiredService<TimeProvider>());
                return new HealthCheckRegistration(
                    options.Name, _ => check, HealthStatus.Degraded, HealthCheckTags.Of(options.Tags, "msghatch-backlog"), options.Timeout);
            });
        }

        ConfigureHealthCheck(Options.DefaultName, configure);
        return this;
    }

    /// <summary>
    /// Adds the check of one channel to the health checks of the host (D430, D431, D434): the stored state of the channel,
    /// up, down for errors with the status <c>DownStatus</c>, or paused with the status <c>Degraded</c>. A claim of the
    /// outbox loop of the channel within <c>TrafficWindow</c> gives its down state with no store call. Else one read of the
    /// down channels serves the runs of <c>CacheDuration</c>, and a run after it starts one read and gives the last state
    /// with no wait. The registration has the failure status <c>Degraded</c>, because the check shows no store error
    /// (D435). It calls <c>AddHealthChecks</c>. The options bind from the section <c>ChannelCheck:{Channel}</c> under the root
    /// of <c>AddMsgHatch</c>, by default <c>MsgHatch:ChannelCheck:{Channel}</c>, and a value from code wins in each order of
    /// the calls. A second call for the same channel adds no second registration, and its change also applies. A channel
    /// that the registry does not have, and a host with no outbox dispatch store, fail the startup validation.
    /// </summary>
    /// <param name="channel">The channel.</param>
    /// <param name="configure">An optional change of the options in code.</param>
    /// <returns>This builder.</returns>
    public MsgHatchBuilder WithChannelHealthCheck(ChannelId channel, Action<ChannelCheckOptions>? configure = null)
    {
        if (Setup.HealthChecks.TryAdd(
            $"{nameof(WithChannelHealthCheck)}:{channel.Name}",
            new HealthCheckSetup(nameof(WithChannelHealthCheck), typeof(IOutboxDispatchStore), channel)))
        {
            Services.AddOptions<ChannelCheckOptions>(channel.Name)
                .Configure(options => options.Name = $"msghatch-channel-{channel.Name}")
                .BindConfiguration($"{SectionPathOf(ChannelCheckOptions.SectionKey)}:{channel.Name}")
                .ValidateOnStart();
            Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ChannelCheckOptions>, ChannelCheckOptionsValidator>());
            AddHealthCheckRegistration<ChannelCheckOptions>(channel.Name, (services, options) =>
            {
                var store = services.GetRequiredService<IChannelStateStore>();
                var time = services.GetRequiredService<TimeProvider>();
                var check = new ChannelHealthCheck(
                    channel, store, services.GetRequiredService<DispatchLoops>(), options, time,
                    services.GetServices<ITransport>().FirstOrDefault(transport => transport.Channel == channel),
                    services.GetRequiredService<ProviderAnswers>().Of(channel),
                    new ChannelMarks(
                        store, services.GetRequiredService<IDispatchSignal>(), services.GetRequiredService<IOptionsMonitor<ChannelDownOptions>>(), time,
                        Loggers.For<OutboxDispatcher>(services)),
                    Loggers.For<OutboxDispatcher>(services));
                return new HealthCheckRegistration(
                    options.Name, _ => check, HealthStatus.Degraded, HealthCheckTags.Of(options.Tags, "msghatch-channel"), options.Timeout);
            });
        }

        ConfigureHealthCheck(channel.Name, configure);
        return this;
    }

    private MsgHatchBuilder WithStoreHealthCheck(
        string optionsName,
        string setupMethod,
        Type dispatchStore,
        string store,
        Action<StoreCheckOptions>? configure,
        Func<IServiceProvider, Func<CancellationToken, ValueTask<StorageCheck>>> checkStorages)
    {
        if (Setup.HealthChecks.TryAdd(setupMethod, new HealthCheckSetup(setupMethod, dispatchStore)))
        {
            Services.AddOptions<StoreCheckOptions>(optionsName)
                .Configure(options => options.Name = $"msghatch-{store}-store")
                .BindConfiguration($"{SectionPathOf(StoreCheckOptions.SectionKey)}:{optionsName}")
                .ValidateOnStart();
            Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<StoreCheckOptions>, StoreCheckOptionsValidator>());
            AddHealthCheckRegistration<StoreCheckOptions>(optionsName, (services, options) =>
            {
                var check = new StoreHealthCheck(
                    store, services.GetRequiredService<DispatchLoops>(), checkStorages(services), options, services.GetRequiredService<TimeProvider>());
                return new HealthCheckRegistration(
                    options.Name, _ => check, options.FailureStatus, HealthCheckTags.Of(options.Tags, "msghatch-store"), options.Timeout);
            });
        }

        ConfigureHealthCheck(optionsName, configure);
        return this;
    }

    private static Func<CancellationToken, ValueTask<StorageCheck>> CheckOneStorage(Func<CancellationToken, ValueTask<Failure?>> check) =>
        async ct => StorageCheck.OfOne(await check(ct));

    /// <summary>
    /// Adds the registration of a check to the options of <c>HealthCheckService</c>, from the options of the check, so the
    /// configuration of the host can change its name, tags, timeout, and statuses (D432). The constructor with a factory
    /// keeps the package free of reflection (D438).
    /// </summary>
    private void AddHealthCheckRegistration<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        string name, Func<IServiceProvider, TOptions, HealthCheckRegistration> registration)
        where TOptions : class
    {
        Services.AddHealthChecks();
        Services.AddSingleton<IConfigureOptions<HealthCheckServiceOptions>>(services => new ConfigureOptions<HealthCheckServiceOptions>(
            options => options.Registrations.Add(registration(services, services.GetRequiredService<IOptionsMonitor<TOptions>>().Get(name)))));
    }

    private void ConfigureHealthCheck<TOptions>(string name, Action<TOptions>? configure)
        where TOptions : class
    {
        if (configure is not null)
        {
            Services.Configure(name, configure);
        }
    }
}
