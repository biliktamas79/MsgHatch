using Microsoft.Extensions.Logging;

namespace MsgHatch.Subscriptions.Management;

/// <summary>
/// The log events of the subscription management API, with event ids of the subscriptions area 1100 to 1199
/// (section 4.16). An event holds the meaningless ids of its fact (D37): the tenant, the subscription, the message type, the
/// channel, and the company and the user of an owner or a filter. No event holds channel settings.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1120, Level = LogLevel.Debug,
        Message = "Subscription manager listed {ChannelCount} channels of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void GetChannelsSucceeded(this ILogger logger, int channelCount, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1121,
        Message = "Subscription manager list of the channels of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetChannelsFailed(
        this ILogger logger, LogLevel level, string? tenant, double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1122, Level = LogLevel.Debug,
        Message = "Subscription manager listed {MessageTypeCount} message types of {MessageType} for the company {CompanyId} and the user {UserId} of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void GetMessageTypesSucceeded(
        this ILogger logger, int messageTypeCount, string? messageType, string? companyId, string? userId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1123,
        Message = "Subscription manager list of the message types of {MessageType} for the company {CompanyId} and the user {UserId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetMessageTypesFailed(
        this ILogger logger, LogLevel level, string? messageType, string? companyId, string? userId, string? tenant, double elapsedMs,
        int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1124, Level = LogLevel.Debug,
        Message = "Subscription manager listed {SubscriptionCount} subscriptions of {MessageType} for the company {CompanyId} and the user {UserId} of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void GetSubscriptionsSucceeded(
        this ILogger logger, int subscriptionCount, string? messageType, string? companyId, string? userId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1125,
        Message = "Subscription manager list of the subscriptions of {MessageType} for the company {CompanyId} and the user {UserId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetSubscriptionsFailed(
        this ILogger logger, LogLevel level, string? messageType, string? companyId, string? userId, string? tenant, double elapsedMs,
        int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1142, Level = LogLevel.Debug,
        Message = "Subscription manager counted {GroupCount} groups of the subscriptions of {MessageType} for the company {CompanyId} and the user {UserId} of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void CountSubscriptionsSucceeded(
        this ILogger logger, int groupCount, string? messageType, string? companyId, string? userId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1143,
        Message = "Subscription manager count of the subscriptions of {MessageType} for the company {CompanyId} and the user {UserId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void CountSubscriptionsFailed(
        this ILogger logger, LogLevel level, string? messageType, string? companyId, string? userId, string? tenant, double elapsedMs,
        int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1126, Level = LogLevel.Debug,
        Message = "Subscription manager read subscription {SubscriptionId} of {MessageType} on {Channel} for the company {CompanyId} and the user {UserId} of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void GetSubscriptionSucceeded(
        this ILogger logger, Guid subscriptionId, string messageType, string? channel, string? companyId, string? userId, string? tenant,
        double elapsedMs);

    [LoggerMessage(
        EventId = 1127,
        Message = "Subscription manager read of subscription {SubscriptionId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetSubscriptionFailed(
        this ILogger logger, LogLevel level, Guid subscriptionId, string? tenant, double elapsedMs, int errorCode, string errorName,
        string? errorMessage);

    [LoggerMessage(
        EventId = 1128, Level = LogLevel.Debug,
        Message = "Subscription manager created subscription {SubscriptionId} of {MessageType} on {Channel} at level {Level} for the company {CompanyId} and the user {UserId} of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void CreateSucceeded(
        this ILogger logger, Guid subscriptionId, string messageType, string? channel, SubscriptionLevel level, string? companyId,
        string? userId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1129,
        Message = "Subscription manager create of a subscription of {MessageType} on {Channel} at level {Level} for the company {CompanyId} and the user {UserId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void CreateFailed(
        this ILogger logger, LogLevel logLevel, string messageType, string? channel, SubscriptionLevel level, string? companyId,
        string? userId, string? tenant, double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1130, Level = LogLevel.Debug,
        Message = "Subscription manager updated subscription {SubscriptionId} of {MessageType} on {Channel} for the company {CompanyId} and the user {UserId} to revision {Revision} of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void UpdateSucceeded(
        this ILogger logger, Guid subscriptionId, string messageType, string? channel, string? companyId, string? userId, int revision,
        string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1131,
        Message = "Subscription manager update of subscription {SubscriptionId} of {MessageType} on {Channel} for the company {CompanyId} and the user {UserId} from revision {ExpectedRevision} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void UpdateFailed(
        this ILogger logger, LogLevel level, Guid subscriptionId, string messageType, string? channel, string? companyId, string? userId,
        int expectedRevision, string? tenant, double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1132, Level = LogLevel.Debug,
        Message = "Subscription manager deleted subscription {SubscriptionId} of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void DeleteSucceeded(this ILogger logger, Guid subscriptionId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1133,
        Message = "Subscription manager delete of subscription {SubscriptionId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void DeleteFailed(
        this ILogger logger, LogLevel level, Guid subscriptionId, string? tenant, double elapsedMs, int errorCode, string errorName,
        string? errorMessage);
}
