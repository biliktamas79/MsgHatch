using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Health;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Telemetry;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Unit.TestTypes.ReadmeHost;
using MsgHatch.Domain.Traffic;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests
{
    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_RootSnippets_EqualTheirSources() => ReadmeCheck.AssertRootSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() =>
        ReadmeCheck.AssertOptionsTables(
            typeof(MsgHatchOptions), typeof(InboxOptions), typeof(RetryOptions), typeof(ChannelDownOptions),
            typeof(TestDeliveryOptions), typeof(RegistryOptions), typeof(TrafficOptions), typeof(ConfiguredTenantOptions), typeof(TenantCacheOptions),
            typeof(DispatchCheckOptions), typeof(StoreCheckOptions), typeof(BacklogCheckOptions), typeof(ChannelCheckOptions), typeof(TelemetryOptions));

    [Fact]
    public async Task UseConfiguredTenants_ExampleOfTheReadme_GivesTheIdsInTheOrderOfTheSettings()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("tenants.json"));
        #region readme:tenants
        services.AddMsgHatch()
            .UseInMemoryStores()
            .UseConfiguredTenants();
        #endregion
        await using var provider = services.Build();

        // Act
        var tenants = await provider.GetRequiredService<ITenantSource>().GetTenantsAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([new TenantId("north"), new TenantId("south")], tenants.Value);
    }

    [Fact]
    public async Task UseTrafficMonitoring_ExampleOfTheReadme_BindsTheHistoryAndRunsTheMonitorUntilTheStop()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("traffic.json"));
        #region readme:traffic
        services.AddMsgHatch()
            .UseInMemoryStores()
            .UseTrafficMonitoring();
        #endregion
        await using var provider = services.Build();
        var monitor = provider.GetRequiredService<ITrafficMonitor>();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var stoppingToken = stop.Token;
        await stop.CancelAsync();

        // Act
        #region readme:traffic-run
        await monitor.RunAsync(stoppingToken);
        #endregion

        // Assert
        Assert.Equal(900, provider.GetRequiredService<IOptions<TrafficOptions>>().Value.HistorySeconds);
    }

    [Fact]
    public async Task WithHealthChecks_ExampleOfTheReadme_GivesTheTagLiveToTheDispatchCheckAndReadyToTheOthers_D430()
    {
        // Arrange
        var services = TestHost.CreateServices();
        #region readme:health-checks
        services.AddMsgHatch()
            .UseInMemoryStores()
            .WithDispatchHealthCheck(static o => o.Tags.Add("live"))
            .WithInboxStoreHealthCheck(static o => o.Tags.Add("ready"))
            .WithOutboxStoreHealthCheck(static o => o.Tags.Add("ready"))
            .WithOutboxBacklogHealthCheck(static o => o.Tags.Add("ready"));
        #endregion
        await using var provider = services.Build();

        // Act
        var checks = provider.Registrations().Select(static registration => (registration.Name, registration.Tags.Contains("live"), registration.Tags.Contains("ready")));

        // Assert
        Assert.Equal(
            [("msghatch-dispatch", true, false), ("msghatch-inbox-store", false, true), ("msghatch-outbox-store", false, true), ("msghatch-outbox-backlog", false, true)],
            checks);
    }

    [Fact]
    public async Task ConfigureTelemetry_ExampleOfTheReadme_SelectsTheParentMode_D452()
    {
        // Arrange
        var services = TestHost.CreateServices();

        // Act
        #region readme:telemetry
        services.AddMsgHatch()
            .UseInMemoryStores()
            .ConfigureTelemetry(o => o.InboxTrace = InboxTraceMode.Parent);
        #endregion
        await using var provider = services.Build();

        // Assert
        Assert.Equal(InboxTraceMode.Parent, provider.GetRequiredService<IOptions<TelemetryOptions>>().Value.InboxTrace);
    }

    [Fact]
    public async Task AddMsgHatch_TelemetrySettingsOfTheReadme_SelectTheParentMode_D453()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("telemetry.json"));
        services.AddMsgHatch().UseInMemoryStores();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<TelemetryOptions>>().Value;

        // Assert
        Assert.Equal(InboxTraceMode.Parent, options.InboxTrace);
    }

    [Fact]
    public async Task AddMsgHatch_SetupOfTheReadme_RegistersTheStoresAndTheLanguageOfTheCode()
    {
        // Arrange
        var services = TestHost.CreateServices();

        // Act
        #region readme:setup
        services.AddMsgHatch(o => o.DefaultLanguage = "hu")
            .UseInMemoryStores();
        #endregion
        await using var provider = services.Build();

        // Assert
        Assert.NotNull(provider.GetRequiredService<IOutboxStore>());
        Assert.Equal("hu", provider.GetRequiredService<IOptions<MsgHatchOptions>>().Value.DefaultLanguage);
    }

    [Fact]
    public async Task AddMsgHatch_SettingsOfTheReadme_BindsTheMsgHatchOptions()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("msghatch-options.json"));
        services.AddMsgHatch().UseInMemoryStores();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<MsgHatchOptions>>().Value;

        // Assert
        Assert.Equal(("hu-HU", false, MsgHatchRoles.Publisher), (options.DefaultLanguage, options.EnableLogging, options.Roles));
    }

    [Fact]
    public async Task AddMsgHatch_DispatchSettingsOfTheReadme_BindsTheOptionsOfTheInboxAndTheOutbox()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("dispatch-options.json"));
        services.AddMsgHatch().UseInMemoryStores();
        await using var provider = services.Build();
        var monitor = provider.GetRequiredService<IOptionsMonitor<InboxOptions>>();

        // Act
        var inbox = monitor.Get("Inbox");
        var outbox = provider.GetRequiredService<IOptionsMonitor<OutboxOptions>>().Get("Outbox");

        // Assert
        Assert.Equal(
            (4, 32, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(2), TimeSpan.FromMinutes(1), false, UnknownTenantHandling.Store),
            (inbox.MaxDegreeOfParallelism, inbox.QueueCapacity, inbox.Lease, inbox.LeaseSafetyMargin, inbox.PollInterval, inbox.MaxPollInterval, inbox.EnablePolling, inbox.UnknownTenant));
        Assert.Equal((16, TimeSpan.FromSeconds(2)), (outbox.MaxDegreeOfParallelism, outbox.PollInterval));
    }

    [Fact]
    public async Task AddMessage_RetrySettingsOfTheReadme_BindTheOptionsOfTheInboxAndOfTheChannel()
    {
        // Arrange
        var emailChannel = new ChannelId("Email");
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("retry-options.json"));
        services.AddMsgHatch()
            .AddNoticeChannel(emailChannel)
            .UseInMemoryStores()
            .AddMessage("OrderPlaced", 1, AppJsonContext.Default.OrderPlaced, m => m
                .WithRouter<OrderPlacedRouter>()
                .AsChannel<OrderNotice, OrderNoticeComposer>(emailChannel, "OrderNotice", 1, AppJsonContext.Default.OrderNotice));
        await using var provider = services.Build();
        var monitor = provider.GetRequiredService<IOptionsMonitor<RetryOptions>>();

        // Act
        var inbox = monitor.Get("Inbox");
        var email = monitor.Get("Email:OrderNotice");

        // Assert
        Assert.Equal(
            (10, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(30), (TimeSpan?)null),
            (inbox.MaxTryCount, inbox.BaseDelay, inbox.MaxDelay, inbox.Expiry));
        Assert.Equal(
            (5, TimeSpan.FromSeconds(2), TimeSpan.FromMinutes(10), (TimeSpan?)TimeSpan.FromDays(1)),
            (email.MaxTryCount, email.BaseDelay, email.MaxDelay, email.Expiry));
    }

    [Fact]
    public async Task AddChannelType_ChannelDownSettingsOfTheReadme_BindTheOptionsOfTheChannel()
    {
        // Arrange
        var emailChannel = new ChannelId("Email");
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("channel-down-options.json"));
        services.AddMsgHatch().UseInMemoryStores().AddNoticeChannel(emailChannel);
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptionsMonitor<ChannelDownOptions>>().Get("Email");

        // Assert
        Assert.Equal((3, TimeSpan.FromMinutes(1)), (options.ErrorThreshold, options.CheckInterval));
    }

    [Fact]
    public async Task AddChannelType_TestDeliverySettingsOfTheReadme_BindTheOptionsOfTheChannel()
    {
        // Arrange
        var signalRChannel = new ChannelId("SignalR");
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("test-delivery-options.json"));
        services.AddMsgHatch().UseInMemoryStores().AddNoticeChannel(signalRChannel);
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptionsMonitor<TestDeliveryOptions>>().Get("SignalR");

        // Assert
        Assert.Equal((TestDeliveryMode.Redirect, "qa-team"), (options.Mode, options.RedirectTo));
    }

    [Fact]
    public async Task UseStoredRegistry_SettingsOfTheReadme_BindTheRefreshInterval()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("registry-options.json"));
        services.AddMsgHatch().UseInMemoryStores().UseStoredRegistry();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<RegistryOptions>>().Value;

        // Assert
        Assert.Equal(TimeSpan.FromMinutes(1), options.RefreshInterval);
    }

    [Fact]
    public async Task UseStoredTenants_SettingsOfTheReadme_BindTheTenantCacheOptions()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("tenant-cache-options.json"));
        services.AddMsgHatch().UseInMemoryStores().UseStoredTenants();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<TenantCacheOptions>>().Value;

        // Assert
        Assert.Equal((TimeSpan.FromMinutes(1), "shop:tenants"), (options.Expiration, options.KeyPrefix));
    }

    [Fact]
    public async Task WithDispatchHealthCheck_SettingsOfTheReadme_BindTheOptions()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("dispatch-check-options.json"));
        services.AddMsgHatch().UseInMemoryStores().WithDispatchHealthCheck();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptionsMonitor<DispatchCheckOptions>>().CurrentValue;

        // Assert
        Assert.Equal(("dispatch-loops", TimeSpan.FromSeconds(10), HealthStatus.Degraded), (options.Name, options.Timeout, options.FailureStatus));
        Assert.Equal(["live"], options.Tags);
    }

    [Fact]
    public async Task WithStoreHealthChecks_SettingsOfTheReadme_BindTheOptionsOfTheInboxAndTheOutbox()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("store-check-options.json"));
        services.AddMsgHatch().UseInMemoryStores().WithInboxStoreHealthCheck().WithOutboxStoreHealthCheck();
        await using var provider = services.Build();
        var monitor = provider.GetRequiredService<IOptionsMonitor<StoreCheckOptions>>();

        // Act
        var inbox = monitor.Get("Inbox");
        var outbox = monitor.Get("Outbox");

        // Assert
        Assert.Equal(
            ("inbox-database", TimeSpan.FromSeconds(10), HealthStatus.Degraded, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(2)),
            (inbox.Name, inbox.Timeout, inbox.FailureStatus, inbox.CacheDuration, inbox.TrafficWindow));
        Assert.Equal(["ready"], inbox.Tags);
        Assert.Equal(("outbox-database", TimeSpan.FromSeconds(20)), (outbox.Name, outbox.CacheDuration));
    }

    [Fact]
    public async Task WithOutboxBacklogHealthCheck_SettingsOfTheReadme_BindTheOptions()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("backlog-check-options.json"));
        services.AddMsgHatch().UseInMemoryStores().WithOutboxBacklogHealthCheck();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptionsMonitor<BacklogCheckOptions>>().CurrentValue;

        // Assert
        Assert.Equal(
            ("outbox-backlog-age", TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(30)),
            (options.Name, options.Timeout, options.CacheDuration, options.StuckAfter));
        Assert.Equal(["ready"], options.Tags);
    }

    [Fact]
    public async Task WithChannelHealthCheck_SettingsOfTheReadme_BindTheOptionsOfTheChannel()
    {
        // Arrange
        var emailChannel = new ChannelId("Email");
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("channel-check-options.json"));
        services.AddMsgHatch().UseInMemoryStores().AddNoticeChannel(emailChannel).WithChannelHealthCheck(emailChannel);
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptionsMonitor<ChannelCheckOptions>>().Get("Email");

        // Assert
        Assert.Equal(
            ("email-channel", TimeSpan.FromSeconds(15), HealthStatus.Unhealthy, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(2), (TimeSpan?)TimeSpan.FromMinutes(10)),
            (options.Name, options.Timeout, options.DownStatus, options.CacheDuration, options.TrafficWindow, options.ProviderCheckAfter));
        Assert.Equal(["ready"], options.Tags);
    }

    [Fact]
    public async Task AcceptAsync_EventOfTheReadme_StoresTheEventInTheInbox()
    {
        // Arrange
        var eventId = new Guid("6f1c2b8e-0d4a-4c3e-9b7a-1e2f3a4b5c6d");
        var ct = TestContext.Current.CancellationToken;
        var services = TestHost.CreateServices();
        services.AddMsgHatch()
            .AddNoticeChannel()
            .UseInMemoryStores()
            .AddMessage("OrderPlaced", 1, AppJsonContext.Default.OrderPlaced, static m => m
                .WithRouter<OrderPlacedRouter>()
                .AsChannel<OrderNotice, OrderNoticeComposer>(NoticeChannel.Id, "OrderNotice", 1, AppJsonContext.Default.OrderNotice));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationService>();

        // Act
        #region readme:accept
        var accepted = await notifications.AcceptAsync(new OrderPlaced("1001", "u1"), new MessageContext(eventId), ct);
        #endregion

        // Assert
        var stored = Assert.IsType<ReceivedMessage<OrderPlaced>>(Assert.Single(provider.GetRequiredService<InMemoryInboxStore>().GetMessages()));
        Assert.Equal((eventId, eventId), (accepted.Value, stored.Delivery.Id));
    }

    [Fact]
    public async Task MsgHatchWorker_FirstMessageOfTheReadme_SendsTheNoticeOfAnAcceptedEventThroughTheTransport()
    {
        // Arrange
        var eventId = new Guid("0b6c1f2a-7d3e-4a5b-8c9d-2e1f0a3b4c5d");
        var ct = TestContext.Current.CancellationToken;
        var sent = Channel.CreateUnbounded<OutgoingMessage>();
        var transport = TestTransports.For(NoticeChannel.Id);
        transport.SendAsync(default!, default, ct).ReturnsForAnyArgs(call =>
        {
            sent.Writer.TryWrite(call.ArgAt<OutgoingMessage>(0));
            return ValueTask.FromResult<FailureOr<PublishReceipt>>(new PublishReceipt("provider-1"));
        });
        var services = TestHost.CreateServices();
        #region readme:first-message
        services.AddMsgHatch()
            .UseInMemoryStores()
            .AddMessage("OrderPlaced", 1, AppJsonContext.Default.OrderPlaced, static m => m
                .WithRouter<OrderPlacedRouter>()
                .AsChannel<OrderNotice, OrderNoticeComposer>(new ChannelId("Notices"), "OrderNotice", 1, AppJsonContext.Default.OrderNotice));
        services.AddHostedService<MsgHatchWorker>();
        #endregion
        services.AddMsgHatch().AddNoticeChannel().UseTransport(_ => transport);
        await using var provider = services.Build();
        provider.GetRequiredService<IStartupValidator>().Validate();
        var worker = (MsgHatchWorker)provider.GetRequiredService<IHostedService>();
        await using var running = new RunningLoop(async stop =>
        {
            await worker.StartAsync(stop);
            await worker.ExecuteTask!;
        });
        await using var scope = provider.CreateAsyncScope();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationService>();

        // Act
        await notifications.AcceptAsync(new OrderPlaced("1001", "u1"), new MessageContext(eventId), ct);

        // Assert
        var message = await sent.Reader.ReadAsync(ct).AsTask().WaitAsync(TestHost.HangGuard, TimeProvider.System, ct);
        Assert.Equal(
            (new DeliveryTarget(DeliveryTargetKind.User, "u1"), (object)new OrderNotice("Order 1001 is placed.")),
            (message.Target, message.Content));
        _ = transport.Received(1).SendAsync(message, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddMsgHatch_RootOfTheReadme_BindsTheOptionsUnderTheRoot()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("root.json"));

        // Act
        #region readme:root
        services.AddMsgHatch(configSectionPath: "App:Messaging")
            .UseInMemoryStores();
        #endregion
        await using var provider = services.Build();

        // Assert
        Assert.Equal(
            ("de", 10),
            (provider.GetRequiredService<IOptions<MsgHatchOptions>>().Value.DefaultLanguage,
                provider.GetRequiredService<IOptionsMonitor<RetryOptions>>().Get("Inbox").MaxTryCount));
    }
}

#region readme:worker
public sealed class MsgHatchWorker(IInboxProcessor inbox, IOutboxDispatcher outbox) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken) =>
        await Task.WhenAll(inbox.RunAsync(stoppingToken).AsTask(), outbox.RunAsync(stoppingToken).AsTask());
}
#endregion
