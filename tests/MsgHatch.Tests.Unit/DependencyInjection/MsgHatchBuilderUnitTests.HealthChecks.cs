using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Health;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.DependencyInjection;

/// <summary>The setup methods of the health checks (D432, D435).</summary>
public sealed partial class MsgHatchBuilderUnitTests
{
    [Fact]
    public async Task WithDispatchHealthCheck_NoOptions_RegistersTheDefaultNameTagsTimeoutAndStatus()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().WithDispatchHealthCheck();
        await using var provider = services.Build();

        // Act
        var registration = provider.Registration("msghatch-dispatch");

        // Assert
        Assert.Equal(
            (HealthStatus.Unhealthy, Timeout.InfiniteTimeSpan),
            (registration.FailureStatus, registration.Timeout));
        Assert.Equal(["msghatch", "msghatch-dispatch"], registration.Tags.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task WithDispatchHealthCheck_OptionsFromCode_RegistersTheNameTagsTimeoutAndStatusOfTheCode()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().WithDispatchHealthCheck(static o =>
        {
            o.Name = "dispatch";
            o.Tags.Add("live");
            o.Timeout = TimeSpan.FromSeconds(2);
            o.FailureStatus = HealthStatus.Degraded;
        });
        await using var provider = services.Build();

        // Act
        var registration = provider.Registration("dispatch");

        // Assert
        Assert.Equal((HealthStatus.Degraded, TimeSpan.FromSeconds(2)), (registration.FailureStatus, registration.Timeout));
        Assert.Equal(["live", "msghatch", "msghatch-dispatch"], registration.Tags.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task WithDispatchHealthCheck_OptionsUnderTheRootMessaging_RegistersTheNameTagsTimeoutAndStatusOfTheConfiguration()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:DispatchCheck:Name"] = "dispatch",
            ["Messaging:DispatchCheck:Tags:0"] = "live",
            ["Messaging:DispatchCheck:Timeout"] = "00:00:02",
            ["Messaging:DispatchCheck:FailureStatus"] = "Degraded",
        });
        services.AddMsgHatch(configSectionPath: "Messaging").UseInMemoryStores().WithDispatchHealthCheck();
        await using var provider = services.Build();

        // Act
        var registration = provider.Registration("dispatch");

        // Assert
        Assert.Equal((HealthStatus.Degraded, TimeSpan.FromSeconds(2)), (registration.FailureStatus, registration.Timeout));
        Assert.Equal(["live", "msghatch", "msghatch-dispatch"], registration.Tags.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task WithDispatchHealthCheck_ChangeInTheFirstCallAndAValueInTheConfiguration_TheValueFromCodeWins()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:DispatchCheck:Name"] = "configuration" });
        services.AddMsgHatch().UseInMemoryStores().WithDispatchHealthCheck(static o => o.Name = "code");
        await using var provider = services.Build();

        // Act
        var names = provider.Registrations().Select(static registration => registration.Name);

        // Assert
        Assert.Equal(["code"], names);
    }

    [Fact]
    public async Task WithDispatchHealthCheck_ChangeInASecondCallAndAValueInTheConfiguration_TheValueFromCodeWins()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:DispatchCheck:Name"] = "configuration" });
        services.AddMsgHatch().UseInMemoryStores().WithDispatchHealthCheck().WithDispatchHealthCheck(static o => o.Name = "code");
        await using var provider = services.Build();

        // Act
        var names = provider.Registrations().Select(static registration => registration.Name);

        // Assert
        Assert.Equal(["code"], names);
    }

    [Fact]
    public async Task WithDispatchHealthCheck_SecondCall_GivesOneRegistrationWithTheChangesOfBothCalls()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores()
            .WithDispatchHealthCheck(static o => o.Name = "dispatch")
            .WithDispatchHealthCheck(static o => o.Tags.Add("live"));
        await using var provider = services.Build();

        // Act
        var registration = Assert.Single(provider.Registrations());

        // Assert
        Assert.Equal("dispatch", registration.Name);
        Assert.Contains("live", registration.Tags);
    }

    [Fact]
    public async Task WithInboxStoreHealthCheck_NoOptions_RegistersTheDefaultNameTagsTimeoutAndStatus()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().WithInboxStoreHealthCheck();
        await using var provider = services.Build();

        // Act
        var registration = provider.Registration("msghatch-inbox-store");

        // Assert
        Assert.Equal((HealthStatus.Unhealthy, Timeout.InfiniteTimeSpan), (registration.FailureStatus, registration.Timeout));
        Assert.Equal(["msghatch", "msghatch-store"], registration.Tags.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task WithOutboxStoreHealthCheck_NoOptions_RegistersTheDefaultNameTagsTimeoutAndStatus()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().WithOutboxStoreHealthCheck();
        await using var provider = services.Build();

        // Act
        var registration = provider.Registration("msghatch-outbox-store");

        // Assert
        Assert.Equal((HealthStatus.Unhealthy, Timeout.InfiniteTimeSpan), (registration.FailureStatus, registration.Timeout));
        Assert.Equal(["msghatch", "msghatch-store"], registration.Tags.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task WithOutboxStoreHealthCheck_StoreOfTheFactory_CallsItsCheckHealthAsync()
    {
        // Arrange
        var store = Substitute.For<IEachOutboxRole>();
        store.CheckHealthAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(null));
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseOutboxDispatchStore(_ => store).WithOutboxStoreHealthCheck();
        await using var provider = services.Build();

        // Act
        var entry = await provider.CheckAsync("msghatch-outbox-store", Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        await store.Received(1).CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WithOutboxStoreHealthCheck_OptionsUnderTheRootMessaging_BindsTheOptionsOfTheConfiguration()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:StoreCheck:Outbox:Name"] = "outbox",
            ["Messaging:StoreCheck:Outbox:Tags:0"] = "ready",
            ["Messaging:StoreCheck:Outbox:Timeout"] = "00:00:02",
            ["Messaging:StoreCheck:Outbox:FailureStatus"] = "Degraded",
            ["Messaging:StoreCheck:Outbox:CacheDuration"] = "00:00:10",
            ["Messaging:StoreCheck:Outbox:TrafficWindow"] = "00:02:00",
            ["Messaging:StoreCheck:Inbox:Name"] = "inbox",
        });
        services.AddMsgHatch(configSectionPath: "Messaging").UseInMemoryStores().WithOutboxStoreHealthCheck();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptionsMonitor<StoreCheckOptions>>().Get("Outbox");

        // Assert
        Assert.Equal(
            ("outbox", TimeSpan.FromSeconds(2), HealthStatus.Degraded, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(2)),
            (options.Name, options.Timeout, options.FailureStatus, options.CacheDuration, options.TrafficWindow));
        Assert.Equal(["ready", "msghatch", "msghatch-store"], provider.Registration("outbox").Tags);
    }

    [Fact]
    public async Task WithInboxStoreHealthCheck_ChangeInTheFirstCallAndAValueInTheConfiguration_TheValueFromCodeWins()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:StoreCheck:Inbox:Name"] = "configuration" });
        services.AddMsgHatch().UseInMemoryStores().WithInboxStoreHealthCheck(static o => o.Name = "code");
        await using var provider = services.Build();

        // Act
        var names = provider.Registrations().Select(static registration => registration.Name);

        // Assert
        Assert.Equal(["code"], names);
    }

    [Fact]
    public async Task WithInboxStoreHealthCheck_SecondCallAndTheOutboxStoreCheck_GivesOneRegistrationForEachStore()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores()
            .WithInboxStoreHealthCheck(static o => o.Name = "inbox")
            .WithInboxStoreHealthCheck(static o => o.Tags.Add("ready"))
            .WithOutboxStoreHealthCheck();
        await using var provider = services.Build();

        // Act
        var registrations = provider.Registrations();

        // Assert
        Assert.Equal(["inbox", "msghatch-outbox-store"], registrations.Select(static registration => registration.Name));
        Assert.Contains("ready", provider.Registration("inbox").Tags);
    }

    [Fact]
    public async Task WithInboxStoreHealthCheck_HostWithNoInboxDispatchStore_FailsTheStartupValidation_D432()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false)
            .UseOutboxStore(static (_, _) => Substitute.For<IOutboxStore>())
            .UseOutboxDispatchStore(static _ => Substitute.For<IEachOutboxRole>())
            .WithInboxStoreHealthCheck(); // no inbox dispatch store
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Single(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("WithInboxStoreHealthCheck needs an IInboxDispatchStore", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithOutboxStoreHealthCheck_HostWithNoOutboxDispatchStore_FailsTheStartupValidation_D432()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false)
            .UseInboxStore(static (_, _) => Substitute.For<IInboxStore>())
            .UseInboxDispatchStore(static _ => Substitute.For<IEachInboxRole>())
            .WithOutboxStoreHealthCheck(); // no outbox dispatch store
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Single(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("WithOutboxStoreHealthCheck needs an IOutboxDispatchStore", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithOutboxBacklogHealthCheck_NoOptions_RegistersTheDefaultNameTagsTimeoutAndTheStatusDegraded_D435()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().WithOutboxBacklogHealthCheck();
        await using var provider = services.Build();

        // Act
        var registration = provider.Registration("msghatch-outbox-backlog");

        // Assert
        Assert.Equal((HealthStatus.Degraded, Timeout.InfiniteTimeSpan), (registration.FailureStatus, registration.Timeout));
        Assert.Equal(["msghatch", "msghatch-backlog"], registration.Tags.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task WithOutboxBacklogHealthCheck_OptionsUnderTheRootMessaging_BindsTheOptionsOfTheConfiguration()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:BacklogCheck:Name"] = "backlog",
            ["Messaging:BacklogCheck:Tags:0"] = "ready",
            ["Messaging:BacklogCheck:Timeout"] = "00:00:02",
            ["Messaging:BacklogCheck:CacheDuration"] = "00:00:10",
            ["Messaging:BacklogCheck:StuckAfter"] = "00:30:00",
        });
        services.AddMsgHatch(configSectionPath: "Messaging").UseInMemoryStores().WithOutboxBacklogHealthCheck();
        await using var provider = services.Build();

        // Act
        var options = provider.GetRequiredService<IOptions<BacklogCheckOptions>>().Value;

        // Assert
        Assert.Equal(
            ("backlog", TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(30)),
            (options.Name, options.Timeout, options.CacheDuration, options.StuckAfter));
        Assert.Equal(["ready", "msghatch", "msghatch-backlog"], provider.Registration("backlog").Tags);
    }

    [Fact]
    public async Task WithOutboxBacklogHealthCheck_ChangeInASecondCallAndAValueInTheConfiguration_TheValueFromCodeWins()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:BacklogCheck:Name"] = "configuration" });
        services.AddMsgHatch().UseInMemoryStores().WithOutboxBacklogHealthCheck().WithOutboxBacklogHealthCheck(static o => o.Name = "code");
        await using var provider = services.Build();

        // Act
        var names = provider.Registrations().Select(static registration => registration.Name);

        // Assert
        Assert.Equal(["code"], names);
    }

    [Fact]
    public async Task WithOutboxBacklogHealthCheck_HostWithNoOutboxDispatchStore_FailsTheStartupValidation_D432()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false)
            .UseInboxStore(static (_, _) => Substitute.For<IInboxStore>())
            .UseInboxDispatchStore(static _ => Substitute.For<IEachInboxRole>())
            .WithOutboxBacklogHealthCheck(); // no outbox dispatch store
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Single(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("WithOutboxBacklogHealthCheck needs an IOutboxDispatchStore", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithChannelHealthCheck_NoOptions_RegistersTheDefaultNameTagsTimeoutAndTheStatusDegraded_D435()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().AddTestChannel().WithChannelHealthCheck(TestChannel.Id);
        await using var provider = services.Build();

        // Act
        var registration = provider.Registration("msghatch-channel-Test");

        // Assert
        Assert.Equal((HealthStatus.Degraded, Timeout.InfiniteTimeSpan), (registration.FailureStatus, registration.Timeout));
        Assert.Equal(["msghatch", "msghatch-channel"], registration.Tags.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task WithChannelHealthCheck_TwoChannelsAndOptionsUnderTheRootMessaging_BindsTheOptionsOfEachChannel()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:ChannelCheck:Test:Name"] = "test",
            ["Messaging:ChannelCheck:Test:Tags:0"] = "ready",
            ["Messaging:ChannelCheck:Test:Timeout"] = "00:00:02",
            ["Messaging:ChannelCheck:Test:DownStatus"] = "Unhealthy",
            ["Messaging:ChannelCheck:Test:CacheDuration"] = "00:00:10",
            ["Messaging:ChannelCheck:Test:TrafficWindow"] = "00:02:00",
        });
        services.AddMsgHatch(configSectionPath: "Messaging").UseInMemoryStores().AddTestChannel().AddSecondTestChannel()
            .WithChannelHealthCheck(TestChannel.Id).WithChannelHealthCheck(TestChannel.SecondId);
        await using var provider = services.Build();
        var monitor = provider.GetRequiredService<IOptionsMonitor<ChannelCheckOptions>>();

        // Act
        var (test, second) = (monitor.Get("Test"), monitor.Get("Second"));

        // Assert
        Assert.Equal(
            ("test", TimeSpan.FromSeconds(2), HealthStatus.Unhealthy, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(2)),
            (test.Name, test.Timeout, test.DownStatus, test.CacheDuration, test.TrafficWindow));
        Assert.Equal(("msghatch-channel-Second", HealthStatus.Degraded), (second.Name, second.DownStatus));
        Assert.Equal(["test", "msghatch-channel-Second"], provider.Registrations().Select(static registration => registration.Name));
    }

    [Fact]
    public async Task WithChannelHealthCheck_ChangeInTheFirstCallAndAValueInTheConfiguration_TheValueFromCodeWins()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { ["MsgHatch:ChannelCheck:Test:Name"] = "configuration" });
        services.AddMsgHatch().UseInMemoryStores().AddTestChannel().WithChannelHealthCheck(TestChannel.Id, static o => o.Name = "code");
        await using var provider = services.Build();

        // Act
        var names = provider.Registrations().Select(static registration => registration.Name);

        // Assert
        Assert.Equal(["code"], names);
    }

    [Fact]
    public async Task WithChannelHealthCheck_ChannelThatTheRegistryDoesNotHave_FailsTheStartupValidation_D432()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false).UseInMemoryStores().AddTestChannel()
            .WithChannelHealthCheck(TestChannel.SecondId); // no channel Second
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Single(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("WithChannelHealthCheck adds a check of the channel Second", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithChannelHealthCheck_TwoChannelsAndNoOutboxDispatchStore_FailsTheStartupValidationOneTime_D432()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false)
            .UseInboxStore(static (_, _) => Substitute.For<IInboxStore>())
            .UseInboxDispatchStore(static _ => Substitute.For<IEachInboxRole>())
            .AddTestChannel().AddSecondTestChannel()
            .WithChannelHealthCheck(TestChannel.Id).WithChannelHealthCheck(TestChannel.SecondId); // no outbox dispatch store
        await using var provider = services.Build();

        // Act
        var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

        // Assert
        Assert.Single(
            Assert.IsType<OptionsValidationException>(exception).Failures,
            static failure => failure.StartsWith("WithChannelHealthCheck needs an IOutboxDispatchStore", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AddMsgHatch_NoHealthCheckCall_RegistersNoHealthCheckService()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores();
        await using var provider = services.Build();

        // Act
        var service = provider.GetService<HealthCheckService>();

        // Assert
        Assert.Null(service);
    }
}
