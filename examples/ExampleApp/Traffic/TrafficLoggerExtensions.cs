namespace ExampleApp.Traffic;

/// <summary>
/// The log events of the live traffic, 9010 to 9019 of the range of the example, as source-generated extension methods
/// of <see cref="ILogger"/>. A window, a count, and a send that succeeds write no log record (D338).
/// </summary>
public static partial class TrafficLoggerExtensions
{
    /// <summary>The event id of <see cref="TrafficStatsStarted"/>.</summary>
    public const int TrafficStatsStartedId = 9010;

    /// <summary>The event id of <see cref="TrafficSimulatorStarted"/>.</summary>
    public const int TrafficSimulatorStartedId = 9011;

    /// <summary>The event id of <see cref="TrafficIntervalChanged"/>.</summary>
    public const int TrafficIntervalChangedId = 9012;

    /// <summary>The event id of <see cref="TrafficWindowSendFailed"/>.</summary>
    public const int TrafficWindowSendFailedId = 9013;

    /// <summary>The event id of <see cref="TrafficCompanyLookupFailed"/>.</summary>
    public const int TrafficCompanyLookupFailedId = 9014;

    /// <summary>The event id of <see cref="SimulatedEventFailed"/>.</summary>
    public const int SimulatedEventFailedId = 9015;

    /// <summary>The stats publisher started.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="defaultIntervalSeconds">The interval of a tenant until the API changes it.</param>
    [LoggerMessage(TrafficStatsStartedId, LogLevel.Information, "The traffic stats start with a default interval of {DefaultIntervalSeconds} s")]
    public static partial void TrafficStatsStarted(this ILogger logger, int defaultIntervalSeconds);

    /// <summary>The traffic simulator started.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="eventsPerSecond">The rate of the simulated events.</param>
    /// <param name="tenants">The tenants of the simulated events.</param>
    [LoggerMessage(TrafficSimulatorStartedId, LogLevel.Information, "The traffic simulator sends {EventsPerSecond} events per second to {Tenants}")]
    public static partial void TrafficSimulatorStarted(this ILogger logger, double eventsPerSecond, string tenants);

    /// <summary>A caller of the interval API changed the interval of a tenant.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tenant">The tenant, or null for the traffic with no tenant.</param>
    /// <param name="seconds">The new interval.</param>
    [LoggerMessage(TrafficIntervalChangedId, LogLevel.Information, "The traffic interval of {Tenant} is {Seconds} s")]
    public static partial void TrafficIntervalChanged(this ILogger logger, string? tenant, int seconds);

    /// <summary>The hub did not accept a window. The next window goes out at its time.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tenant">The tenant of the window.</param>
    /// <param name="company">The company of the window, or null for the window of the tenant.</param>
    /// <param name="exception">The error of the send.</param>
    [LoggerMessage(TrafficWindowSendFailedId, LogLevel.Warning, "The traffic window of {Tenant} {Company} did not go out")]
    public static partial void TrafficWindowSendFailed(this ILogger logger, string? tenant, string? company, Exception exception);

    /// <summary>The recipient directory gave an error for the company of a user, so the rows of the user appear only in the window of the tenant.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tenant">The tenant.</param>
    /// <param name="errorType">The name of the error type.</param>
    [LoggerMessage(TrafficCompanyLookupFailedId, LogLevel.Warning, "The traffic stats could not read the company of a user of {Tenant}: {ErrorType}")]
    public static partial void TrafficCompanyLookupFailed(this ILogger logger, string? tenant, string errorType);

    /// <summary>The inbox did not accept a simulated event.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tenant">The tenant of the event.</param>
    /// <param name="messageType">The message type.</param>
    /// <param name="errorType">The name of the error type.</param>
    [LoggerMessage(SimulatedEventFailedId, LogLevel.Warning, "A simulated event {MessageType} of {Tenant} failed: {ErrorType}")]
    public static partial void SimulatedEventFailed(this ILogger logger, string tenant, string messageType, string errorType);
}
