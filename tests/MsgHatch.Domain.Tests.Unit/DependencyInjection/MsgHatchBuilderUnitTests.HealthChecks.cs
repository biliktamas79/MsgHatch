using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit.DependencyInjection;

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
