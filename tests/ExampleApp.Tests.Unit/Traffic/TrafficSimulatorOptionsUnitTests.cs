using ExampleApp.Traffic;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>The validation of the settings of the traffic simulator (D340).</summary>
public sealed class TrafficSimulatorOptionsUnitTests
{
    public static TheoryData<string, TrafficSimulatorOptions, bool> OptionsRows => new()
    {
        { "defaults", new TrafficSimulatorOptions(), true },
        { "rate below 0.1", new TrafficSimulatorOptions { EventsPerSecond = 0.09 }, false },
        { "rate 0.1", new TrafficSimulatorOptions { EventsPerSecond = 0.1 }, true },
        { "rate 100", new TrafficSimulatorOptions { EventsPerSecond = 100 }, true },
        { "rate above 100", new TrafficSimulatorOptions { EventsPerSecond = 100.01 }, false },
        { "all weights 0", Weighted(new() { ["A"] = 0, ["B"] = 0, ["C"] = 0, ["D"] = 0, ["E"] = 0, ["F"] = 0 }), false },
        { "a negative weight", Weighted(new() { ["A"] = -1, ["B"] = 1 }), false },
        { "an unknown message type", Weighted(new() { ["G"] = 1 }), false },
        { "a type left out with 0", Weighted(new() { ["A"] = 0, ["B"] = 1 }), true },
        { "a tenant that is not valid", new TrafficSimulatorOptions { Tenants = [""] }, false },
        { "a tenant two times", new TrafficSimulatorOptions { Tenants = ["north", "north"] }, false },
        { "one tenant", new TrafficSimulatorOptions { Tenants = ["north"] }, true },
        { "test share below 0", new TrafficSimulatorOptions { TestShare = -1 }, false },
        { "test share 0", new TrafficSimulatorOptions { TestShare = 0 }, true },
        { "test share 100", new TrafficSimulatorOptions { TestShare = 100 }, true },
        { "test share above 100", new TrafficSimulatorOptions { TestShare = 101 }, false },
    };

    [Theory]
    [MemberData(nameof(OptionsRows))]
    public void Validate_Settings_GiveTheResult(string row, TrafficSimulatorOptions options, bool valid)
    {
        // Act
        var result = new TrafficSimulatorOptionsValidator().Validate(name: null, options);

        // Assert
        Assert.Equal((row, valid), (row, result.Succeeded));
    }

    [Fact]
    public void EffectiveTenants_NoTenants_GivesNorthAndSouth()
    {
        // Arrange
        var options = new TrafficSimulatorOptions();

        // Act
        var tenants = options.EffectiveTenants;

        // Assert
        Assert.Equal(["north", "south"], tenants);
    }

    private static TrafficSimulatorOptions Weighted(Dictionary<string, int> weights) => new() { Weights = weights };
}
