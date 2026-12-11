using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;

namespace MsgHatch.Subscriptions;

/// <summary>
/// The log events of the subscription store, the recipient directory, and the subscription router, with event ids of the
/// subscriptions area 1100 to 1199 (section 4.16). An event holds the meaningless ids of its fact (D37): the tenant, the
/// subscription, the message, the message type, the channel, and the company and the user of an owner, a filter, or a target.
/// No event holds an address, a language of a profile, channel settings, or a domain event.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1100, Level = LogLevel.Debug,
        Message = "Subscription store found {SubscriptionCount} subscriptions of {MessageType} for {CompanyCount} companies and {UserCount} users of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void FindForDeliverySucceeded(
        this ILogger logger, int subscriptionCount, string messageType, int companyCount, int userCount, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1101,
        Message = "Subscription store find of {MessageType} for {CompanyCount} companies and {UserCount} users of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void FindForDeliveryFailed(
        this ILogger logger, LogLevel level, string messageType, int companyCount, int userCount, string? tenant, double elapsedMs,
        int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1102, Level = LogLevel.Debug,
        Message = "Subscription store query of {MessageType} for the company {CompanyId} and the user {UserId} gave {SubscriptionCount} subscriptions of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void QuerySucceeded(
        this ILogger logger, string? messageType, string? companyId, string? userId, int subscriptionCount, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1103,
        Message = "Subscription store query of {MessageType} for the company {CompanyId} and the user {UserId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void QueryFailed(
        this ILogger logger, LogLevel level, string? messageType, string? companyId, string? userId, string? tenant, double elapsedMs,
        int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1140, Level = LogLevel.Debug,
        Message = "Subscription store count of {MessageType} for the company {CompanyId} and the user {UserId} gave {GroupCount} groups of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void CountSucceeded(
        this ILogger logger, string? messageType, string? companyId, string? userId, int groupCount, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1141,
        Message = "Subscription store count of {MessageType} for the company {CompanyId} and the user {UserId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void CountFailed(
        this ILogger logger, LogLevel level, string? messageType, string? companyId, string? userId, string? tenant, double elapsedMs,
        int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1104, Level = LogLevel.Debug,
        Message = "Subscription store read subscription {SubscriptionId} of {MessageType} on {Channel} for the company {CompanyId} and the user {UserId} of tenant {Tenant}, found {Found}, in {ElapsedMs} ms")]
    public static partial void GetSucceeded(
        this ILogger logger, Guid subscriptionId, string? messageType, string? channel, string? companyId, string? userId, string? tenant,
        bool found, double elapsedMs);

    [LoggerMessage(
        EventId = 1105,
        Message = "Subscription store read of subscription {SubscriptionId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetFailed(
        this ILogger logger, LogLevel level, Guid subscriptionId, string? tenant, double elapsedMs, int errorCode, string errorName,
        string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1106, Level = LogLevel.Debug,
        Message = "Subscription store added subscription {SubscriptionId} of {MessageType} on {Channel} at level {Level} for the company {CompanyId} and the user {UserId} of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void AddSucceeded(
        this ILogger logger, Guid subscriptionId, string messageType, string? channel, SubscriptionLevel level, string? companyId,
        string? userId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1107,
        Message = "Subscription store add of subscription {SubscriptionId} of {MessageType} on {Channel} at level {Level} for the company {CompanyId} and the user {UserId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void AddFailed(
        this ILogger logger, LogLevel logLevel, Guid subscriptionId, string messageType, string? channel, SubscriptionLevel level,
        string? companyId, string? userId, string? tenant, double elapsedMs, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1108, Level = LogLevel.Debug,
        Message = "Subscription store updated subscription {SubscriptionId} of {MessageType} on {Channel} for the company {CompanyId} and the user {UserId} to revision {Revision} of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void UpdateSucceeded(
        this ILogger logger, Guid subscriptionId, string messageType, string? channel, string? companyId, string? userId, int revision,
        string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1109,
        Message = "Subscription store update of subscription {SubscriptionId} of {MessageType} on {Channel} for the company {CompanyId} and the user {UserId} from revision {ExpectedRevision} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void UpdateFailed(
        this ILogger logger, LogLevel level, Guid subscriptionId, string messageType, string? channel, string? companyId, string? userId,
        int expectedRevision, string? tenant, double elapsedMs, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1110, Level = LogLevel.Debug,
        Message = "Subscription store deleted subscription {SubscriptionId} of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void DeleteSucceeded(this ILogger logger, Guid subscriptionId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1111,
        Message = "Subscription store delete of subscription {SubscriptionId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void DeleteFailed(
        this ILogger logger, LogLevel level, Guid subscriptionId, string? tenant, double elapsedMs, int errorCode, string errorName,
        string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 1112, Level = LogLevel.Debug,
        Message = "Recipient directory gave {ProfileCount} profiles of {UserCount} users of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void GetUsersSucceeded(this ILogger logger, int profileCount, int userCount, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1113,
        Message = "Recipient directory read of {UserCount} users of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetUsersFailed(
        this ILogger logger, LogLevel level, int userCount, string? tenant, double elapsedMs, int errorCode, string errorName,
        string? errorMessage);

    [LoggerMessage(
        EventId = 1114, Level = LogLevel.Debug,
        Message = "Recipient directory gave {ProfileCount} profiles of the users of the company {CompanyId} of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void GetCompanyUsersSucceeded(this ILogger logger, int profileCount, string companyId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1115,
        Message = "Recipient directory read of the users of the company {CompanyId} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetCompanyUsersFailed(
        this ILogger logger, LogLevel level, string companyId, string? tenant, double elapsedMs, int errorCode, string errorName,
        string? errorMessage);

    [LoggerMessage(
        EventId = 1116, Level = LogLevel.Debug,
        Message = "Recipient directory gave {ProfileCount} profiles of {CompanyCount} companies of tenant {Tenant} in {ElapsedMs} ms. The company of a read of one company is {CompanyId}")]
    public static partial void GetCompaniesSucceeded(
        this ILogger logger, int profileCount, int companyCount, string? companyId, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 1117,
        Message = "Recipient directory read of {CompanyCount} companies of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}. The company of a read of one company is {CompanyId}")]
    public static partial void GetCompaniesFailed(
        this ILogger logger, LogLevel level, int companyCount, string? companyId, string? tenant, double elapsedMs, int errorCode, string errorName,
        string? errorMessage);

    [LoggerMessage(
        EventId = 1118, Level = LogLevel.Debug,
        Message = "Subscription router applied opt-out {SubscriptionId} at level {Level} on channel {Channel} for the user {UserId} and the company {CompanyId} for message {MessageId} of {MessageType} of tenant {Tenant} with flags {MessageFlags}")]
    public static partial void OptOutApplied(
        this ILogger logger, Guid messageId, string messageType, string channel, Guid subscriptionId, SubscriptionLevel level, string? userId,
        string? companyId, string? tenant, MessageFlags messageFlags);
}
