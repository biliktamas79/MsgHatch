using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ExampleApp.Traffic;

/// <summary>
/// The SignalR hub of the traffic simulator (D340, D349). The traffic hub of the library knows no simulator, so the
/// example keeps this small hub for the rate of the simulated events. Only the operator sets the rate, because the rate
/// applies to all tenants.
/// </summary>
/// <param name="simulator">The traffic simulator.</param>
[Authorize]
public sealed class TrafficSimulatorHub(TrafficSimulator simulator) : Hub
{
    /// <summary>Gives the state of the simulator, and tells whether the caller may set its rate.</summary>
    /// <returns>The state of the simulator.</returns>
    public TrafficSimulatorState GetSimulator() =>
        new(simulator.Enabled, TrafficAccess.CanSetEventsPerSecond(Context.User!), simulator.EventsPerSecond);

    /// <summary>Sets the simulated events of each second for all tenants.</summary>
    /// <param name="eventsPerSecond">The rate, 0.1 to 100.</param>
    /// <returns>Null, or the error type <c>Rejected</c> or <c>ValidationFailed</c>.</returns>
    public string? SetEventsPerSecond(double eventsPerSecond)
    {
        if (!TrafficAccess.CanSetEventsPerSecond(Context.User!))
        {
            return TrafficSimulatorNames.Rejected;
        }

        if (eventsPerSecond is not (>= TrafficSimulatorOptions.MinEventsPerSecond and <= TrafficSimulatorOptions.MaxEventsPerSecond))
        {
            return TrafficSimulatorNames.ValidationFailed;
        }

        simulator.EventsPerSecond = eventsPerSecond;
        return null;
    }
}
