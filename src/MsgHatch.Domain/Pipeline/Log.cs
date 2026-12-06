using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;

namespace MsgHatch.Domain.Pipeline;

/// <summary>The log events of the pipeline, the routers, and the notification service, with the event ids 1000 to 1099 (section 4.16).</summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1000, Level = LogLevel.Debug,
        Message = "Router of {MessageType} gave {RouteCount} routes for message {MessageId} of tenant {Tenant} with flags {MessageFlags} in {ElapsedMs} ms")]
    public static partial void RouteSucceeded(
        this ILogger logger, string messageType, int routeCount, Guid messageId, string? tenant, MessageFlags messageFlags,
        double elapsedMs);

    [LoggerMessage(
        EventId = 1001,
        Message = "Router of {MessageType} failed for message {MessageId} of tenant {Tenant} with flags {MessageFlags} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void RouteFailed(
        this ILogger logger, LogLevel level, string messageType, Guid messageId, string? tenant, MessageFlags messageFlags,
        double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1002, Level = LogLevel.Debug,
        Message = "Payload loader of {MessageType} gave {PayloadCount} payloads for {RouteCount} routes of message {MessageId} of tenant {Tenant} with flags {MessageFlags} in {ElapsedMs} ms")]
    public static partial void LoadSucceeded(
        this ILogger logger, string messageType, int payloadCount, int routeCount, Guid messageId, string? tenant,
        MessageFlags messageFlags, double elapsedMs);

    [LoggerMessage(
        EventId = 1003,
        Message = "Payload loader of {MessageType} failed for {RouteCount} routes of message {MessageId} of tenant {Tenant} with flags {MessageFlags} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void LoadFailed(
        this ILogger logger, LogLevel level, string messageType, int routeCount, Guid messageId, string? tenant,
        MessageFlags messageFlags, double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1004, Level = LogLevel.Debug,
        Message = "Processed message {MessageId} of the event type {EventType} of tenant {Tenant} with flags {MessageFlags}: {Stored} stored and {Failed} failed in {ElapsedMs} ms")]
    public static partial void ProcessSucceeded(
        this ILogger logger, Guid messageId, string eventType, string? tenant, MessageFlags messageFlags, int stored, int failed,
        double elapsedMs);

    [LoggerMessage(
        EventId = 1005,
        Message = "Processing of message {MessageId} of the event type {EventType} of tenant {Tenant} with flags {MessageFlags} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void ProcessFailed(
        this ILogger logger, LogLevel level, Guid messageId, string eventType, string? tenant, MessageFlags messageFlags,
        double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1006, Level = LogLevel.Debug,
        Message = "Previewed message {MessageId} of the event type {EventType} of tenant {Tenant} with flags Test: {RouteCount} routes in {ElapsedMs} ms")]
    public static partial void PreviewSucceeded(
        this ILogger logger, Guid messageId, string eventType, string? tenant, int routeCount, double elapsedMs);

    [LoggerMessage(
        EventId = 1007,
        Message = "Preview of message {MessageId} of the event type {EventType} of tenant {Tenant} with flags Test failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void PreviewFailed(
        this ILogger logger, LogLevel level, Guid messageId, string eventType, string? tenant, double elapsedMs, int errorCode,
        string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1008, Level = LogLevel.Debug,
        Message = "Accepted message {MessageId} of the event type {EventType} of tenant {Tenant} with flags {MessageFlags} into the inbox in {ElapsedMs} ms")]
    public static partial void AcceptSucceeded(
        this ILogger logger, Guid messageId, string eventType, string? tenant, MessageFlags messageFlags, double elapsedMs);

    [LoggerMessage(
        EventId = 1009,
        Message = "Accept of message {MessageId} of the event type {EventType} of tenant {Tenant} with flags {MessageFlags} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void AcceptFailed(
        this ILogger logger, LogLevel level, Guid messageId, string eventType, string? tenant, MessageFlags messageFlags,
        double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1010, Level = LogLevel.Warning,
        Message = "Dispatch signal notify of the topic {Topic} for message {MessageId} of {MessageType} of tenant {Tenant} with flags {MessageFlags} failed: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void NotifyFailed(
        this ILogger logger, string topic, Guid messageId, string messageType, string? tenant, MessageFlags messageFlags, int errorCode,
        string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1011, Level = LogLevel.Information,
        Message = "Message {MessageId} of the disabled message type {MessageType} of tenant {Tenant} with flags {MessageFlags} stored nothing")]
    public static partial void MessageTypeDisabled(
        this ILogger logger, Guid messageId, string messageType, string? tenant, MessageFlags messageFlags);

    [LoggerMessage(
        EventId = 1012, Level = LogLevel.Debug,
        Message = "Skipped the route of message {MessageId} of {MessageType} of tenant {Tenant} with flags {MessageFlags} for the user {UserId} and the company {CompanyId} on the disabled channel {Channel}")]
    public static partial void RouteSkipped(
        this ILogger logger, Guid messageId, string messageType, string? tenant, MessageFlags messageFlags, string? userId, string? companyId,
        string channel);

    [LoggerMessage(
        EventId = 1013, Level = LogLevel.Warning,
        Message = "Route of message {MessageId} of {MessageType} of tenant {Tenant} with flags {MessageFlags} for the user {UserId} and the company {CompanyId} on the channel {Channel} failed: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void RouteOfAChannelFailed(
        this ILogger logger, Guid messageId, string messageType, string? tenant, MessageFlags messageFlags, string? userId, string? companyId,
        string channel, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1014, Level = LogLevel.Warning,
        Message = "Message {MessageId} of {MessageType} of tenant {Tenant} with flags {MessageFlags} goes on, but the tenant source of the host has no such tenant")]
    public static partial void UnknownTenantStored(this ILogger logger, Guid messageId, string messageType, string? tenant, MessageFlags messageFlags);
}
