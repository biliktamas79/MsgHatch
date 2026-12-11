using Microsoft.Extensions.Logging;

namespace MsgHatch.Domain.Delivery;

/// <summary>
/// The log events of the transports, with the event ids 1350 to 1399 of the outbox area (section 4.16), because a
/// transport sends the messages of the outbox.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1350, Level = LogLevel.Debug,
        Message = "Transport sent outgoing message {OutgoingMessageId} of the received message {MessageId} of {MessageType} on {Channel} of tenant {Tenant} for the user {UserId} and the company {CompanyId} with flags {MessageFlags} in {ElapsedMs} ms")]
    public static partial void SendSucceeded(
        this ILogger logger, Guid outgoingMessageId, Guid messageId, string messageType, string channel, string? tenant, string? userId,
        string? companyId, MessageFlags messageFlags, double elapsedMs);

    [LoggerMessage(
        EventId = 1351,
        Message = "Transport send of outgoing message {OutgoingMessageId} of the received message {MessageId} of {MessageType} on {Channel} of tenant {Tenant} for the user {UserId} and the company {CompanyId} with flags {MessageFlags} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void SendFailed(
        this ILogger logger, LogLevel level, Guid outgoingMessageId, Guid messageId, string messageType, string channel, string? tenant,
        string? userId, string? companyId, MessageFlags messageFlags, double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1352, Level = LogLevel.Debug,
        Message = "Transport health check of {Channel} succeeded in {ElapsedMs} ms")]
    public static partial void CheckHealthSucceeded(this ILogger logger, string channel, double elapsedMs);

    [LoggerMessage(
        EventId = 1353,
        Message = "Transport health check of {Channel} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void CheckHealthFailed(
        this ILogger logger, LogLevel level, string channel, double elapsedMs, int errorCode, string errorName, string? errorMessage);
}
