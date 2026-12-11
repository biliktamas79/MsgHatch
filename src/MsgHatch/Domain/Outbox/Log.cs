using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;

namespace MsgHatch.Domain.Outbox;

/// <summary>The log events of the outbox, with the event ids 1300 to 1399 (section 4.16).</summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1300, Level = LogLevel.Debug,
        Message = "Outbox AddAsync stored {Count} messages of the received message {MessageId} of {MessageType} of tenant {Tenant} with flags {MessageFlags} in {ElapsedMs} ms")]
    public static partial void AddSucceeded(
        this ILogger logger, int count, Guid? messageId, string? messageType, string? tenant, MessageFlags messageFlags, double elapsedMs);

    [LoggerMessage(
        EventId = 1301,
        Message = "Outbox AddAsync of {Count} messages of the received message {MessageId} of {MessageType} of tenant {Tenant} with flags {MessageFlags} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void AddFailed(
        this ILogger logger, LogLevel level, int count, Guid? messageId, string? messageType, string? tenant, MessageFlags messageFlags,
        double elapsedMs, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1302, Level = LogLevel.Debug,
        Message = "Outbox DeleteTestDataAsync deleted {Count} messages in {ElapsedMs} ms")]
    public static partial void DeleteTestDataSucceeded(this ILogger logger, int count, double elapsedMs);

    [LoggerMessage(
        EventId = 1303,
        Message = "Outbox DeleteTestDataAsync failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void DeleteTestDataFailed(
        this ILogger logger, LogLevel level, double elapsedMs, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1304, Level = LogLevel.Debug,
        Message = "Outbox ClaimDueAsync claimed {Count} messages of {Channel} with the down reason {DownReason} in {ElapsedMs} ms")]
    public static partial void ClaimSucceeded(
        this ILogger logger, int count, string channel, ChannelDownReason? downReason, double elapsedMs);

    [LoggerMessage(
        EventId = 1305,
        Message = "Outbox ClaimDueAsync of {Channel} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void ClaimFailed(
        this ILogger logger, LogLevel level, string channel, double elapsedMs, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1306, Level = LogLevel.Debug,
        Message = "Outbox RecordTryAsync recorded try {TryNumber} with the outcome {Outcome} of outgoing message {OutgoingMessageId} of the received message {MessageId} of {MessageType} on {Channel} of tenant {Tenant} for the user {UserId} and the company {CompanyId} with flags {MessageFlags} in {ElapsedMs} ms")]
    public static partial void RecordTrySucceeded(
        this ILogger logger, int tryNumber, PublishOutcome outcome, Guid outgoingMessageId, Guid messageId, string messageType,
        string channel, string? tenant, string? userId, string? companyId, MessageFlags messageFlags, double elapsedMs);

    [LoggerMessage(
        EventId = 1307,
        Message = "Outbox RecordTryAsync of try {TryNumber} with the outcome {Outcome} of outgoing message {OutgoingMessageId} of the received message {MessageId} of {MessageType} on {Channel} of tenant {Tenant} for the user {UserId} and the company {CompanyId} with flags {MessageFlags} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void RecordTryFailed(
        this ILogger logger, LogLevel level, int tryNumber, PublishOutcome outcome, Guid outgoingMessageId, Guid messageId,
        string messageType, string channel, string? tenant, string? userId, string? companyId, MessageFlags messageFlags, double elapsedMs,
        int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1308, Level = LogLevel.Debug,
        Message = "Outbox GetDownChannelsAsync gave {Count} down channels in {ElapsedMs} ms")]
    public static partial void GetDownChannelsSucceeded(this ILogger logger, int count, double elapsedMs);

    [LoggerMessage(
        EventId = 1309,
        Message = "Outbox GetDownChannelsAsync failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetDownChannelsFailed(
        this ILogger logger, LogLevel level, double elapsedMs, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1310, Level = LogLevel.Debug,
        Message = "Outbox {Operation} of {Channel} with the reason {Reason} gave {Changed} in {ElapsedMs} ms")]
    public static partial void ChannelStateChangeSucceeded(
        this ILogger logger, string operation, string channel, ChannelDownReason? reason, bool changed, double elapsedMs);

    [LoggerMessage(
        EventId = 1311,
        Message = "Outbox {Operation} of {Channel} with the reason {Reason} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void ChannelStateChangeFailed(
        this ILogger logger, LogLevel level, string operation, string channel, ChannelDownReason? reason, double elapsedMs,
        int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1320, Level = LogLevel.Debug,
        Message = "Outbox GetChannelStatesAsync gave {Count} channel state rows in {ElapsedMs} ms")]
    public static partial void GetChannelStatesSucceeded(this ILogger logger, int count, double elapsedMs);

    [LoggerMessage(
        EventId = 1321,
        Message = "Outbox GetChannelStatesAsync failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetChannelStatesFailed(
        this ILogger logger, LogLevel level, double elapsedMs, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(EventId = 1312, Level = LogLevel.Information, Message = "Outbox dispatcher started its loops")]
    public static partial void DispatcherStarted(this ILogger logger);

    [LoggerMessage(EventId = 1313, Level = LogLevel.Information, Message = "Outbox dispatcher stopped its loops")]
    public static partial void DispatcherStopped(this ILogger logger);

    [LoggerMessage(
        EventId = 1314, Level = LogLevel.Debug,
        Message = "Outbox DispatchPendingAsync claimed {Claimed} messages: {Succeeded} succeeded, {Retried} retried, and {Failed} failed in {ElapsedMs} ms")]
    public static partial void DispatchPendingSucceeded(
        this ILogger logger, int claimed, int succeeded, int retried, int failed, double elapsedMs);

    [LoggerMessage(
        EventId = 1315,
        Message = "Outbox DispatchPendingAsync failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void DispatchPendingFailed(
        this ILogger logger, LogLevel level, double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1316, Level = LogLevel.Debug,
        Message = "Outbox {Operation} gave the count {Count} in {ElapsedMs} ms")]
    public static partial void ManagementSucceeded(this ILogger logger, string operation, int count, double elapsedMs);

    [LoggerMessage(
        EventId = 1317,
        Message = "Outbox {Operation} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void ManagementFailed(
        this ILogger logger, LogLevel level, string operation, double elapsedMs, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1318, Level = LogLevel.Debug,
        Message = "Outbox {Operation} of tenant {Tenant} for the outgoing message {OutgoingMessageId}, the received message {MessageId}, the message type {MessageType}, the channel {Channel}, the user {UserId}, and the company {CompanyId} gave the count {Count} in {ElapsedMs} ms")]
    public static partial void TenantManagementSucceeded(
        this ILogger logger, string operation, string? tenant, Guid? outgoingMessageId, Guid? messageId, string? messageType,
        string? channel, string? userId, string? companyId, int count, double elapsedMs);

    [LoggerMessage(
        EventId = 1319,
        Message = "Outbox {Operation} of tenant {Tenant} for the outgoing message {OutgoingMessageId}, the received message {MessageId}, the message type {MessageType}, the channel {Channel}, the user {UserId}, and the company {CompanyId} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void TenantManagementFailed(
        this ILogger logger, LogLevel level, string operation, string? tenant, Guid? outgoingMessageId, Guid? messageId,
        string? messageType, string? channel, string? userId, string? companyId, double elapsedMs, int errorCode, string errorName,
        string? errorMessage, Exception? exception);
}
