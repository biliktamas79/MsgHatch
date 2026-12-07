using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;

namespace MsgHatch.Domain.Dispatch;

/// <summary>The log events of the dispatch loops, with the event ids 1400 to 1499 (section 4.16).</summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1400, Level = LogLevel.Error,
        Message = "Dispatch of outgoing message {OutgoingMessageId} of the received message {MessageId} of {MessageType} on {Channel} of tenant {Tenant} for the user {UserId} and the company {CompanyId} with flags {MessageFlags} failed with an exception: {ErrorCode} {ErrorName}")]
    public static partial void OutgoingMessageFailed(
        this ILogger logger, Guid outgoingMessageId, Guid messageId, string messageType, string channel, string? tenant, string? userId,
        string? companyId, MessageFlags messageFlags, int errorCode, string errorName, Exception exception);

    [LoggerMessage(
        EventId = 1401, Level = LogLevel.Error,
        Message = "Processing of received message {MessageId} of {MessageType} of tenant {Tenant} with flags {MessageFlags} failed with an exception: {ErrorCode} {ErrorName}")]
    public static partial void ReceivedMessageFailed(
        this ILogger logger, Guid messageId, string messageType, string? tenant, MessageFlags messageFlags, int errorCode,
        string errorName, Exception exception);

    [LoggerMessage(
        EventId = 1402, Level = LogLevel.Error,
        Message = "Channel {Channel} is down for all its publishers after transient errors in a row: {ErrorCode} {ErrorName}")]
    public static partial void ChannelDown(this ILogger logger, string channel, int? errorCode, string? errorName);

    [LoggerMessage(
        EventId = 1403, Level = LogLevel.Information,
        Message = "Channel {Channel} is up again after a health check, after {DownSeconds} seconds down")]
    public static partial void ChannelUp(this ILogger logger, string channel, double downSeconds);

    [LoggerMessage(
        EventId = 1404, Level = LogLevel.Error,
        Message = "A claim round of the dispatch loop of {Topic} failed with an exception, and the loop tries again after {DelaySeconds} seconds")]
    public static partial void ClaimRoundFailed(this ILogger logger, string topic, double delaySeconds, Exception exception);

    [LoggerMessage(
        EventId = 1405, Level = LogLevel.Information,
        Message = "Received message {MessageId} of {MessageType} of tenant {Tenant} with flags {MessageFlags} lost its lease before its result was recorded, so another claim processes it")]
    public static partial void ReceivedMessageLeaseLost(
        this ILogger logger, Guid messageId, string messageType, string? tenant, MessageFlags messageFlags);

    [LoggerMessage(
        EventId = 1406, Level = LogLevel.Information,
        Message = "The dispatch loop of {Topic} released {Released} of {Count} claimed messages that did not start")]
    public static partial void ClaimedMessagesReleased(this ILogger logger, string topic, int released, int count);

    [LoggerMessage(
        EventId = 1407, Level = LogLevel.Warning,
        Message = "The dispatch loop of {Topic} did not release {Count} claimed messages that did not start: {ErrorCode} {ErrorName} {ErrorMessage}. They are due again when their lease ends")]
    public static partial void ClaimedMessagesReleaseFailed(
        this ILogger logger, string topic, int count, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1408, Level = LogLevel.Warning,
        Message = "The dispatch loop of {Topic} released claimed messages that did not start, but the notify of the topic failed: {ErrorCode} {ErrorName} {ErrorMessage}. The loops of other processes claim them at their next poll")]
    public static partial void ReleasedMessagesNotifyFailed(
        this ILogger logger, string topic, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1409, Level = LogLevel.Warning,
        Message = "Channel {Channel} is up again, but the notify of its topic failed: {ErrorCode} {ErrorName} {ErrorMessage}. The loops of the other processes send its messages at their next poll")]
    public static partial void ChannelUpNotifyFailed(
        this ILogger logger, string channel, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1410, Level = LogLevel.Error,
        Message = "Outgoing message {OutgoingMessageId} of the received message {MessageId} of {MessageType} on {Channel} of tenant {Tenant} for the user {UserId} and the company {CompanyId} with flags {MessageFlags} was sent with the try {TryNumber}, but the record of the try failed 2 times: {ErrorCode} {ErrorName} {ErrorMessage}. The next claim in this process records the try with no send")]
    public static partial void SentTryNotRecorded(
        this ILogger logger, Guid outgoingMessageId, Guid messageId, string messageType, string channel, string? tenant, string? userId,
        string? companyId, MessageFlags messageFlags, int tryNumber, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1411, Level = LogLevel.Error,
        Message = "Outgoing message {OutgoingMessageId} of the received message {MessageId} of {MessageType} on {Channel} of tenant {Tenant} for the user {UserId} and the company {CompanyId} with flags {MessageFlags} failed with no send after {ClaimCount} claims and {TryCount} recorded tries")]
    public static partial void OutgoingMessageEndedByTheClaimLimit(
        this ILogger logger, Guid outgoingMessageId, Guid messageId, string messageType, string channel, string? tenant, string? userId,
        string? companyId, MessageFlags messageFlags, int claimCount, int tryCount);

    [LoggerMessage(
        EventId = 1412, Level = LogLevel.Error,
        Message = "Received message {MessageId} of {MessageType} of tenant {Tenant} with flags {MessageFlags} failed with no pipeline run after {ClaimCount} claims and {TryCount} recorded tries")]
    public static partial void ReceivedMessageEndedByTheClaimLimit(
        this ILogger logger, Guid messageId, string messageType, string? tenant, MessageFlags messageFlags, int claimCount, int tryCount);
}
