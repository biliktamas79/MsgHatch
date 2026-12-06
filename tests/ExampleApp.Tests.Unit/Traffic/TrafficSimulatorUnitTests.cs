using ExampleApp.Channels;
using ExampleApp.Recipients;
using ExampleApp.Traffic;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Data.Sqlite.Tests.Unit.TestTypes;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using static ExampleApp.Tests.Unit.TestTypes.ExampleHost;
using static ExampleApp.Tests.Unit.TestTypes.TrafficTenants;
using ExampleApp.Tests.Unit.TestTypes;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>The traffic simulator (D340) on a SQLite file: its seed of the tenants, its rate, and its mix.</summary>
public sealed class TrafficSimulatorUnitTests : IDisposable
{
    private static readonly Dictionary<string, int> _weights = new() { ["A"] = 5, ["B"] = 1, ["C"] = 2, ["D"] = 2, ["E"] = 1, ["F"] = 1 };
    private readonly Dictionary<string, string?> _database = TestDatabases.NewSection();
    private readonly FakeTimeProvider _time = new(TestHost.Start);
    private readonly ServiceProvider _services;

    public TrafficSimulatorUnitTests()
    {
        var services = CreateServices(_database, _time);
        services.AddExampleMsgHatch().UseEmailClient<LogEmailClient>();
        _services = services.BuildServiceProvider();
    }

    public void Dispose()
    {
        _services.Dispose();
        _database.Delete();
    }

    [Theory]
    [InlineData(0.0, "A")]
    [InlineData(0.41, "A")]
    [InlineData(0.42, "B")]
    [InlineData(0.5, "C")]
    [InlineData(0.99, "F")]
    [InlineData(0.9999999, "F")]
    public void PickType_RollOfTheDefaultWeights_GivesTheTypeOfItsPart(double roll, string expected)
    {
        // Act
        var type = TrafficSimulator.PickType(_weights, roll);

        // Assert
        Assert.Equal(expected, type);
    }

    [Fact]
    public void PickType_TypeWithWeightZero_IsNeverPicked()
    {
        // Arrange
        Dictionary<string, int> weights = new() { ["A"] = 0, ["B"] = 1 };

        // Act
        var types = (TrafficSimulator.PickType(weights, 0.0), TrafficSimulator.PickType(weights, 0.9999999));

        // Assert
        Assert.Equal(("B", "B"), types);
    }

    [Fact]
    public async Task SeedTenantsAsync_SecondCall_KeepsTheScenarioOfEachTenantAndGivesNoConflict()
    {
        // Arrange
        var simulator = Simulator(new TrafficSimulatorOptions());
        await simulator.SeedTenantsAsync(["north", "south"], Ct);

        // Act
        var exception = await Record.ExceptionAsync(() => simulator.SeedTenantsAsync(["north", "south"], Ct));

        // Assert
        Assert.Equal((null, true, true), (exception, await HasUsersAsync(North), await HasUsersAsync(South)));
    }

    [Fact]
    public async Task TickAsync_OneSecondAtFiveEventsPerSecond_AcceptsFiveEvents()
    {
        // Arrange
        await _services.SaveTenantsAsync([.. TrafficSimulatorOptions.DefaultTenants]);
        var simulator = Simulator(new TrafficSimulatorOptions { EventsPerSecond = 5 });
        await simulator.SeedTenantsAsync(TrafficSimulatorOptions.DefaultTenants, Ct);
        _time.Advance(TimeSpan.FromSeconds(1));

        // Act
        await simulator.TickAsync(Ct);

        // Assert
        Assert.Equal(5, await ReceivedAsync(North) + await ReceivedAsync(South));
    }

    [Fact]
    public async Task TickAsync_HalfAnEventPerSecond_CarriesThePartOfAnEventToTheNextTick()
    {
        // Arrange
        await _services.SaveTenantsAsync([.. TrafficSimulatorOptions.DefaultTenants]);
        var simulator = Simulator(new TrafficSimulatorOptions { EventsPerSecond = 0.5, Tenants = ["north"] });
        await simulator.SeedTenantsAsync(["north"], Ct);
        _time.Advance(TimeSpan.FromSeconds(1));
        await simulator.TickAsync(Ct);
        var afterOneSecond = await ReceivedAsync(North);
        _time.Advance(TimeSpan.FromSeconds(1));

        // Act
        await simulator.TickAsync(Ct);

        // Assert
        Assert.Equal((0, 1), (afterOneSecond, await ReceivedAsync(North)));
    }

    [Fact]
    public async Task TickAsync_EventsPerSecondSetAfterTheStart_AcceptsTheEventsOfTheNewRate()
    {
        // Arrange
        await _services.SaveTenantsAsync([.. TrafficSimulatorOptions.DefaultTenants]);
        var simulator = Simulator(new TrafficSimulatorOptions { EventsPerSecond = 1, Tenants = ["north"] });
        await simulator.SeedTenantsAsync(["north"], Ct);
        simulator.EventsPerSecond = 4;
        _time.Advance(TimeSpan.FromSeconds(1));

        // Act
        await simulator.TickAsync(Ct);

        // Assert
        Assert.Equal(4, await ReceivedAsync(North));
    }

    [Fact]
    public async Task TickAsync_TestShareOfAllEvents_MarksEachEventAsTest()
    {
        // Arrange
        await _services.SaveTenantsAsync([.. TrafficSimulatorOptions.DefaultTenants]);
        var simulator = Simulator(new TrafficSimulatorOptions { EventsPerSecond = 4, Tenants = ["north"], TestShare = 100 });
        await simulator.SeedTenantsAsync(["north"], Ct);
        _time.Advance(TimeSpan.FromSeconds(1));

        // Act
        await simulator.TickAsync(Ct);

        // Assert
        Assert.Equal((4, 0), (await ReceivedAsync(North), await ReceivedAsync(North, includeTest: false)));
    }

    [Fact]
    public async Task StartAsync_NotEnabled_SeedsNoTenant()
    {
        // Arrange
        var simulator = Simulator(new TrafficSimulatorOptions { Enabled = false });

        // Act
        await simulator.StartAsync(Ct);
        await simulator.ExecuteTask!.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.False(await HasUsersAsync(North));
    }

    private TrafficSimulator Simulator(TrafficSimulatorOptions options) =>
        ActivatorUtilities.CreateInstance<TrafficSimulator>(_services, Options.Create(options));

    private async Task<bool> HasUsersAsync(TenantId tenant)
    {
        await using var scope = _services.CreateAsyncScope();
        var directory = ActivatorUtilities.CreateInstance<ExampleRecipientDirectory>(scope.ServiceProvider, TenantKey.For(tenant));
        return (await directory.HasUsersAsync(Ct)).Value;
    }

    private async Task<long> ReceivedAsync(TenantId tenant, bool includeTest = true)
    {
        await using var scope = _services.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredKeyedService<IDeliveryQueries>(TenantKey.For(tenant));
        var traffic = await queries.GetTrafficAsync(new TrafficQuery(IncludeTest: includeTest), Ct);
        return traffic.Value.Inbox.Sum(static count => count.Count);
    }
}
