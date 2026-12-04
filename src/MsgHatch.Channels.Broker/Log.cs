using Microsoft.Extensions.Logging;

namespace MsgHatch.Channels.Broker;

/// <summary>The log events of the broker clients, with event ids of the broker area 2300 to 2399 (section 4.16).</summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 2300, Level = LogLevel.Debug,
        Message = "Broker client published outgoing message {OutgoingMessageId} of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void PublishSucceeded(this ILogger logger, Guid outgoingMessageId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2301,
        Message = "Broker client publish of outgoing message {OutgoingMessageId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void PublishFailed(
        this ILogger logger, LogLevel level, Guid outgoingMessageId, string? tenant, double elapsedMs, int errorCode, string errorName,
        string? errorMessage);

    [LoggerMessage(
        EventId = 2302, Level = LogLevel.Debug,
        Message = "Broker client health check succeeded in {ElapsedMs} ms")]
    public static partial void CheckHealthSucceeded(this ILogger logger, double elapsedMs);

    [LoggerMessage(
        EventId = 2303,
        Message = "Broker client health check failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void CheckHealthFailed(
        this ILogger logger, LogLevel level, double elapsedMs, int errorCode, string errorName, string? errorMessage);
}
