namespace ExampleApp.Traffic;

// AdminUiExample compiles this file too, as a linked source file (D341). It holds only types of the base class library.

/// <summary>The traffic of one tenant, or of one company of a tenant, in one closed second (D338).</summary>
/// <param name="Tenant">The tenant, or null for the traffic with no tenant.</param>
/// <param name="Company">The company, or null for the traffic of the whole tenant.</param>
/// <param name="SecondUtc">The start of the second.</param>
/// <param name="Received">The received events. Only the traffic of a whole tenant has them.</param>
/// <param name="Outgoing">The tries of the outgoing messages.</param>
public sealed record TrafficSecond(
    string? Tenant,
    string? Company,
    DateTime SecondUtc,
    IReadOnlyList<ReceivedTraffic> Received,
    IReadOnlyList<OutgoingTraffic> Outgoing);

/// <summary>The received events of one message type in one second.</summary>
/// <param name="MessageType">The message type.</param>
/// <param name="Test">True for the test events.</param>
/// <param name="Processed">The events that the inbox loop completed.</param>
/// <param name="FailedTries">The failed tries of the events.</param>
public sealed record ReceivedTraffic(string MessageType, bool Test, long Processed, long FailedTries);

/// <summary>The tries of one message type, channel, and outcome in one second.</summary>
/// <param name="MessageType">The message type.</param>
/// <param name="Channel">The channel.</param>
/// <param name="Outcome">The outcome of the tries, for example <c>Succeeded</c> or <c>Suppressed</c>.</param>
/// <param name="Test">True for the tries of test messages.</param>
/// <param name="Tries">The tries.</param>
public sealed record OutgoingTraffic(string MessageType, string Channel, string Outcome, bool Test, long Tries);

/// <summary>A tenant that a caller of the traffic hub may watch (D339).</summary>
/// <param name="Tenant">The tenant, or null for the traffic with no tenant.</param>
/// <param name="CanWatchTenant">True when the caller may watch all traffic of the tenant.</param>
/// <param name="Companies">The companies of the tenant that the caller may watch.</param>
public sealed record TrafficScope(string? Tenant, bool CanWatchTenant, IReadOnlyList<string> Companies);

/// <summary>The answer of <c>Watch</c>: an error, or the kept seconds of the scope for the backfill of the chart.</summary>
/// <param name="ErrorType">Null, <c>ValidationFailed</c>, or <c>Forbidden</c>.</param>
/// <param name="HistorySeconds">The seconds that the server keeps, which the page keeps too.</param>
/// <param name="Seconds">The kept seconds of the scope, oldest first, or empty for an error.</param>
public sealed record TrafficWatch(string? ErrorType, int HistorySeconds, IReadOnlyList<TrafficSecond> Seconds);

/// <summary>The state of the traffic simulator for the page (D340).</summary>
/// <param name="Enabled">True when the simulator sends events.</param>
/// <param name="CanSetEventsPerSecond">True when the caller may set the rate.</param>
/// <param name="EventsPerSecond">The simulated events of each second.</param>
public sealed record TrafficSimulatorState(bool Enabled, bool CanSetEventsPerSecond, double EventsPerSecond);

/// <summary>The routes, the hub methods, and the limits of the live traffic.</summary>
public static class TrafficNames
{
    /// <summary>The route of the traffic hub.</summary>
    public const string HubRoute = "/hubs/traffic";

    /// <summary>The client method that gets each closed <see cref="TrafficSecond"/>.</summary>
    public const string SecondMethod = "TrafficSecond";

    /// <summary>The hub method that gives the scopes of the caller.</summary>
    public const string GetScopesMethod = "GetScopes";

    /// <summary>The hub method that joins a scope, and gives a <see cref="TrafficWatch"/>.</summary>
    public const string WatchMethod = "Watch";

    /// <summary>The hub method that gives the <see cref="TrafficSimulatorState"/>.</summary>
    public const string GetSimulatorMethod = "GetSimulator";

    /// <summary>The hub method that sets the simulated events of each second.</summary>
    public const string SetEventsPerSecondMethod = "SetEventsPerSecond";

    /// <summary>The rates of the select of the page.</summary>
    public static IReadOnlyList<double> EventsPerSecondChoices { get; } = [0.5, 1, 2, 5, 10, 20, 50, 100];

    /// <summary>The error type of a scope outside the rights of the caller.</summary>
    public const string Forbidden = "Forbidden";

    /// <summary>The shortest interval of a bar of the page, in seconds.</summary>
    public const int MinIntervalSeconds = 1;

    /// <summary>The longest interval of a bar of the page, in seconds.</summary>
    public const int MaxIntervalSeconds = 10;
}
