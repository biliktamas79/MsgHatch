namespace ExampleApp.Traffic;

// AdminUiExample compiles this file too, as a linked source file (D349). It holds only types of the base class library.

/// <summary>The state of the traffic simulator for the page of the simulator (D340, D349).</summary>
/// <param name="Enabled">True when the simulator sends events.</param>
/// <param name="CanSetEventsPerSecond">True when the caller may set the rate.</param>
/// <param name="EventsPerSecond">The simulated events of each second.</param>
public sealed record TrafficSimulatorState(bool Enabled, bool CanSetEventsPerSecond, double EventsPerSecond);

/// <summary>The route, the methods, and the rates of the hub of the simulator.</summary>
public static class TrafficSimulatorNames
{
    /// <summary>The route of the hub of the simulator.</summary>
    public const string HubRoute = "/hubs/simulator";

    /// <summary>The hub method that gives the <see cref="TrafficSimulatorState"/>.</summary>
    public const string GetSimulatorMethod = "GetSimulator";

    /// <summary>The hub method that sets the simulated events of each second.</summary>
    public const string SetEventsPerSecondMethod = "SetEventsPerSecond";

    /// <summary>The error type of a caller that may not set the rate.</summary>
    public const string Rejected = "Rejected";

    /// <summary>The error type of a rate outside 0.1 to 100.</summary>
    public const string ValidationFailed = "ValidationFailed";

    /// <summary>The rates of the select of the page.</summary>
    public static IReadOnlyList<double> EventsPerSecondChoices { get; } = [0.5, 1, 2, 5, 10, 20, 50, 100];
}
