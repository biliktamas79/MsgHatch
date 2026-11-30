namespace ExampleApp.Traffic;

// AdminUiExample compiles this file too, as a linked source file (D341). It holds only types of the base class library.

/// <summary>The traffic of one tenant, or of one company of a tenant, in one window (D338).</summary>
/// <param name="Tenant">The tenant, or null for the traffic with no tenant.</param>
/// <param name="Company">The company, or null for the window of the whole tenant.</param>
/// <param name="WindowStartUtc">The start of the window.</param>
/// <param name="WindowEndUtc">The end of the window.</param>
/// <param name="IntervalSeconds">The length of the window in seconds, which is the interval of the tenant.</param>
/// <param name="Received">The received events. Only the window of a tenant has them.</param>
/// <param name="Outgoing">The tries of the outgoing messages.</param>
public sealed record TrafficStats(
    string? Tenant,
    string? Company,
    DateTime WindowStartUtc,
    DateTime WindowEndUtc,
    int IntervalSeconds,
    IReadOnlyList<ReceivedTraffic> Received,
    IReadOnlyList<OutgoingTraffic> Outgoing);

/// <summary>The received events of one message type in one window.</summary>
/// <param name="MessageType">The message type.</param>
/// <param name="Test">True for the test events.</param>
/// <param name="Processed">The events that the inbox loop completed.</param>
/// <param name="FailedTries">The failed tries of the events.</param>
public sealed record ReceivedTraffic(string MessageType, bool Test, long Processed, long FailedTries);

/// <summary>The tries of one message type, channel, and outcome in one window.</summary>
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
/// <param name="CanSetInterval">True when the caller may set the interval of the tenant.</param>
public sealed record TrafficScope(string? Tenant, bool CanWatchTenant, IReadOnlyList<string> Companies, bool CanSetInterval);

/// <summary>The interval of a tenant, the body of the interval API.</summary>
/// <param name="Seconds">The interval in seconds.</param>
public sealed record TrafficInterval(int Seconds);

/// <summary>The routes, the hub methods, and the limits of the live traffic.</summary>
public static class TrafficNames
{
    /// <summary>The route of the traffic hub.</summary>
    public const string HubRoute = "/hubs/traffic";

    /// <summary>The route of the interval API, with the query value <c>tenant</c>.</summary>
    public const string IntervalRoute = "/api/traffic/interval";

    /// <summary>The client method that gets each <see cref="TrafficStats"/>.</summary>
    public const string StatsMethod = "TrafficStats";

    /// <summary>The hub method that gives the scopes of the caller.</summary>
    public const string GetScopesMethod = "GetScopes";

    /// <summary>The hub method that joins a scope. It gives null, or the name of the error type.</summary>
    public const string WatchMethod = "Watch";

    /// <summary>The error type of a scope or an interval outside the rights of the caller.</summary>
    public const string Forbidden = "Forbidden";

    /// <summary>The shortest interval in seconds.</summary>
    public const int MinIntervalSeconds = 1;

    /// <summary>The longest interval in seconds.</summary>
    public const int MaxIntervalSeconds = 10;
}
