using Microsoft.Extensions.Logging;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The log events of the delivery management, with the event ids 1800 to 1899 (section 4.16). An event of a message holds the
/// meaningless ids of its call (D37): the outgoing message, the received message, the message type, the channel, the user,
/// and the company. Each id that the call does not name is null.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1800, Level = LogLevel.Debug,
        Message = "Delivery {Operation} of tenant {Tenant} for the outgoing message {OutgoingMessageId}, the received message {MessageId}, the message type {MessageType}, the channel {Channel}, the user {UserId}, and the company {CompanyId} gave the count {Count} in {ElapsedMs} ms")]
    public static partial void ReadSucceeded(
        this ILogger logger, string operation, string? tenant, Guid? outgoingMessageId, Guid? messageId, string? messageType,
        string? channel, string? userId, string? companyId, int count, double elapsedMs);

    [LoggerMessage(
        EventId = 1801,
        Message = "Delivery {Operation} of tenant {Tenant} for the outgoing message {OutgoingMessageId}, the received message {MessageId}, the message type {MessageType}, the channel {Channel}, the user {UserId}, and the company {CompanyId} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void OperationFailed(
        this ILogger logger, LogLevel level, string operation, string? tenant, Guid? outgoingMessageId, Guid? messageId,
        string? messageType, string? channel, string? userId, string? companyId, double elapsedMs, int errorCode, string errorName,
        string? errorMessage);

    [LoggerMessage(
        EventId = 1802, Level = LogLevel.Information,
        Message = "Delivery {Operation} of channel {Channel} completed in {ElapsedMs} ms")]
    public static partial void ChannelChanged(this ILogger logger, string operation, string channel, double elapsedMs);

    [LoggerMessage(
        EventId = 1803, Level = LogLevel.Information,
        Message = "Delivery {Operation} of tenant {Tenant} with the filters {Filters} for the outgoing message {OutgoingMessageId}, the received message {MessageId}, the message type {MessageType}, the channel {Channel}, the user {UserId}, and the company {CompanyId} matched {Matched} and changed {Changed} messages in {ElapsedMs} ms")]
    public static partial void MessagesChanged(
        this ILogger logger, string operation, string? tenant, string filters, Guid? outgoingMessageId, Guid? messageId,
        string? messageType, string? channel, string? userId, string? companyId, int matched, int changed, double elapsedMs);

    [LoggerMessage(
        EventId = 1804, Level = LogLevel.Information,
        Message = "Delivery {Operation} deleted {InboxMessages} received and {OutboxMessages} outgoing messages, {AttachmentDays} attachment day folders, and {StaticVersions} static versions in {ElapsedMs} ms")]
    public static partial void MessagesDeleted(
        this ILogger logger, string operation, int inboxMessages, int outboxMessages, int attachmentDays, int staticVersions, double elapsedMs);

    [LoggerMessage(
        EventId = 1805, Level = LogLevel.Warning,
        Message = "Delivery {Operation} of tenant {Tenant} stored its change, but the notify of the topic {Topic} failed: {ErrorCode} {ErrorName} {ErrorMessage}. The loops find the messages at their next poll")]
    public static partial void ChangeNotifyFailed(
        this ILogger logger, string operation, string? tenant, string topic, int errorCode, string errorName, string? errorMessage,
        Exception? exception);
}
