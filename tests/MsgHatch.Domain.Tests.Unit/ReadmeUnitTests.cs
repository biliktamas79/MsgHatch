using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Health;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Telemetry;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Domain.Tests.Unit;

/// <summary>The examples of the README of the package run as tests, and the README check compares them (D311).</summary>
public sealed class ReadmeUnitTests
{
    [Fact]
    public void Readme_Snippets_EqualTheirSources() => ReadmeCheck.AssertSnippets();

    [Fact]
    public void Readme_OptionsTables_NameEachOption() =>
        ReadmeCheck.AssertOptionsTables(
            typeof(MsgHatchOptions), typeof(DispatchOptions), typeof(RetryOptions), typeof(ChannelDownOptions),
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
    public async Task AddMsgHatch_SettingsOfTheReadme_BindsEachOption()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: ReadmeCheck.ReadSettings("options.json"));

        // Act
        #region readme:setup
        services.AddMsgHatch(o => o.DefaultLanguage = "hu")
            .UseInMemoryStores();
        #endregion
        services.AddMsgHatch().UseStoredRegistry();
        await using var provider = services.Build();

        // Assert
        Assert.NotNull(provider.GetRequiredService<IOutboxStore>());
        Assert.Equal("hu", provider.GetRequiredService<IOptions<MsgHatchOptions>>().Value.DefaultLanguage);
        Assert.Equal(16, provider.GetRequiredService<IOptionsMonitor<DispatchOptions>>().Get("Outbox").MaxDegreeOfParallelism);
        Assert.Equal(10, provider.GetRequiredService<IOptionsMonitor<RetryOptions>>().Get("Inbox").MaxTryCount);
        Assert.Equal(TimeSpan.FromMinutes(1), provider.GetRequiredService<IOptions<RegistryOptions>>().Value.RefreshInterval);
    }

    [Fact]
    public async Task AcceptAsync_EventOfTheReadme_StoresTheEventInTheInbox()
    {
        // Arrange
        var eventId = new Guid("6f1c2b8e-0d4a-4c3e-9b7a-1e2f3a4b5c6d");
        var ct = TestContext.Current.CancellationToken;
        var services = TestHost.CreateServices();
        services.AddMsgHatch()
            .AddTestChannel()
            .UseInMemoryStores()
            .AddMessage("TestEvent", 2, TestJsonContext.Default.TestEvent, static m => m
                .WithRouter<TwoRouteTestRouter>()
                .AsChannel<TestEnvelope, TestEnvelopeComposer>(TestChannel.Id, "TestEnvelope", 1, TestJsonContext.Default.TestEnvelope));
        await using var provider = services.Build();
        await using var scope = provider.CreateAsyncScope();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationService>();

        // Act
        #region readme:accept
        var accepted = await notifications.AcceptAsync(new TestEvent("order 1001"), new MessageContext(eventId), ct);
        #endregion

        // Assert
        var stored = Assert.IsType<ReceivedMessage<TestEvent>>(Assert.Single(provider.GetRequiredService<InMemoryInboxStore>().GetMessages()));
        Assert.Equal((eventId, eventId), (accepted.Value, stored.Delivery.Id));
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
