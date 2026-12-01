namespace ExampleApp.Traffic;

/// <summary>
/// The log events of the traffic simulator, 9010 to 9019 of the range of the example, as source-generated extension
/// methods of <see cref="ILogger"/>. The library logs the traffic monitoring with its own events (D343).
/// </summary>
public static partial class TrafficLoggerExtensions
{
    /// <summary>The event id of <see cref="TrafficSimulatorStarted"/>.</summary>
    public const int TrafficSimulatorStartedId = 9011;

    /// <summary>The event id of <see cref="SimulatedEventFailed"/>.</summary>
    public const int SimulatedEventFailedId = 9015;

    /// <summary>The traffic simulator started.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="eventsPerSecond">The rate of the simulated events.</param>
    /// <param name="tenants">The tenants of the simulated events.</param>
    [LoggerMessage(TrafficSimulatorStartedId, LogLevel.Information, "The traffic simulator sends {EventsPerSecond} events per second to {Tenants}")]
    public static partial void TrafficSimulatorStarted(this ILogger logger, double eventsPerSecond, string tenants);

    /// <summary>The inbox did not accept a simulated event.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tenant">The tenant of the event.</param>
    /// <param name="messageType">The message type.</param>
    /// <param name="errorType">The name of the error type.</param>
    [LoggerMessage(SimulatedEventFailedId, LogLevel.Warning, "A simulated event {MessageType} of {Tenant} failed: {ErrorType}")]
    public static partial void SimulatedEventFailed(this ILogger logger, string tenant, string messageType, string errorType);
}
