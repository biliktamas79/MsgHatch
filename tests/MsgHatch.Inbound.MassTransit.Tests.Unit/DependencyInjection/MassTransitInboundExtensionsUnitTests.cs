using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Inbound.MassTransit.DependencyInjection;
using MsgHatch.Inbound.MassTransit.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Inbound.MassTransit.Tests.Unit.DependencyInjection;

/// <summary><c>UseMassTransitInbound</c>, its options, and its startup checks (section 4.7, D417, D418).</summary>
public sealed class MassTransitInboundExtensionsUnitTests
{
    private const string _section = MsgHatchOptions.DefaultSectionKey + ":" + MassTransitInboundOptions.SectionKey;

    [Fact]
    public async Task UseMassTransitInbound_ConfigSectionPath_BindsTheModeUnderTheRoot()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            ["Messaging:MassTransitInbound:Mode"] = "Accept",
            [$"{_section}:Mode"] = "Process",
        });
        services.AddMsgHatch(configSectionPath: "Messaging").UseMassTransitInbound();
        await using var provider = services.Build();

        // Act
        var options = provider.InboundOptions();

        // Assert
        Assert.Equal(MassTransitInboundMode.Accept, options.Mode);
    }

    [Fact]
    public async Task UseMassTransitInbound_ModeInTheSection_ReachesTheOptions()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { [$"{_section}:Mode"] = "Accept" });
        services.AddMsgHatch().UseMassTransitInbound();
        await using var provider = services.Build();

        // Act
        var options = provider.InboundOptions();

        // Assert
        Assert.Equal(MassTransitInboundMode.Accept, options.Mode);
    }

    [Fact]
    public async Task UseMassTransitInbound_ModeFromCode_WinsOverTheSection()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?> { [$"{_section}:Mode"] = "Accept" });
        services.AddMsgHatch().UseMassTransitInbound(static o => o.Mode = MassTransitInboundMode.Process);
        await using var provider = services.Build();

        // Act
        var options = provider.InboundOptions();

        // Assert
        Assert.Equal(MassTransitInboundMode.Process, options.Mode);
    }

    [Fact]
    public async Task UseMassTransitInbound_NoSetting_UsesTheModeProcess()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseMassTransitInbound();
        await using var provider = services.Build();

        // Act
        var options = provider.InboundOptions();

        // Assert
        Assert.Equal(MassTransitInboundMode.Process, options.Mode);
    }

    [Fact]
    public async Task Validate_AcceptWithNoInboxStore_FailsTheCheckOfTheInboxStore()
    {
        // Arrange
        var services = TestHost.CreateServices();
        PublisherHost(services).UseMassTransitInbound(static o => o.Mode = MassTransitInboundMode.Accept); // no inbox store
        await using var provider = services.Build();

        // Act
        var failures = StartupFailures(provider);

        // Assert
        Assert.Equal(["UseMassTransitInbound with the mode Accept needs an inbox store"], AdapterRules(failures));
    }

    [Fact]
    public async Task Validate_AcceptWithAScopedInboxStore_FailsTheCheckOfTheLifetime()
    {
        // Arrange
        var services = TestHost.CreateServices();
        PublisherHost(services)
            .UseInboxStore(static (_, _) => Substitute.For<IInboxStore>(), lifetime: ServiceLifetime.Scoped) // the inbox in the transaction of the host
            .UseMassTransitInbound(static o => o.Mode = MassTransitInboundMode.Accept);
        await using var provider = services.Build();

        // Act
        var failures = StartupFailures(provider);

        // Assert
        Assert.Equal(["UseMassTransitInbound with the mode Accept needs an inbox store with the lifetime Singleton"], AdapterRules(failures));
    }

    [Fact]
    public async Task Validate_AcceptWithASingletonInboxStore_PassesTheChecksOfTheAdapter()
    {
        // Arrange
        var services = TestHost.CreateServices();
        PublisherHost(services).UseInMemoryStores().UseMassTransitInbound(static o => o.Mode = MassTransitInboundMode.Accept);
        await using var provider = services.Build();

        // Act
        var failures = StartupFailures(provider);

        // Assert
        Assert.Empty(AdapterRules(failures));
    }

    [Fact]
    public async Task Validate_ProcessWithOnlyTheRolePublisher_FailsTheCheckOfTheRoles()
    {
        // Arrange
        var services = TestHost.CreateServices(configuration: new Dictionary<string, string?>
        {
            [$"{MsgHatchOptions.DefaultSectionKey}:Roles"] = "Publisher", // no role Consumer
        });
        PublisherHost(services).UseInMemoryStores().UseMassTransitInbound();
        await using var provider = services.Build();

        // Act
        var failures = StartupFailures(provider);

        // Assert
        Assert.Equal(["UseMassTransitInbound with the mode Process needs the role Consumer"], AdapterRules(failures));
    }

    [Fact]
    public async Task Validate_ProcessWithNoInboxStore_PassesTheChecksOfTheAdapter()
    {
        // Arrange
        var services = TestHost.CreateServices();
        PublisherHost(services).UseMassTransitInbound();
        await using var provider = services.Build();

        // Act
        var failures = StartupFailures(provider);

        // Assert
        Assert.Empty(AdapterRules(failures));
    }

    private static MsgHatchBuilder PublisherHost(IServiceCollection services) =>
        services.AddMsgHatch().AddTestChannel().UseTransport(static _ => TestTransports.For(TestChannel.Id));

    /// <summary>The rule of each failure of the adapter: the start of its text up to the first comma.</summary>
    private static string[] AdapterRules(string[] failures) =>
        [.. failures.Where(static text => text.StartsWith("UseMassTransitInbound ", StringComparison.Ordinal))
            .Select(static text => text[..text.IndexOf(',', StringComparison.Ordinal)])];

    private static string[] StartupFailures(IServiceProvider provider) =>
        Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate) switch
        {
            null => [],
            OptionsValidationException one => [.. one.Failures],
            AggregateException many => [.. many.InnerExceptions.OfType<OptionsValidationException>().SelectMany(static e => e.Failures)],
            var other => throw new InvalidOperationException("The startup validation threw an exception that is not an options failure.", other),
        };
}
