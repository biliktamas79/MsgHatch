using Microsoft.Extensions.Logging;

namespace MsgHatch.Subscriptions.Caching;

/// <summary>
/// The log events of the subscription caching wrapper, with event ids of the subscriptions area 1100 to 1199
/// (section 4.16). An event holds the meaningless ids of its fact (D37): the tenant, the message type, and the company and
/// the user of an owner. No event holds a cache key.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1134, Level = LogLevel.Debug,
        Message = "Subscription cache had {HitCount} hits and {MissCount} misses of the owners of {MessageType} of tenant {Tenant}")]
    public static partial void FindForDeliveryCached(this ILogger logger, int hitCount, int missCount, string messageType, string? tenant);

    [LoggerMessage(
        EventId = 1135, Level = LogLevel.Warning,
        Message = "Subscription cache backend {Operation} of {MessageType} for the company {CompanyId} and the user {UserId} of tenant {Tenant} failed: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void BackendFailed(
        this ILogger logger, string operation, string? messageType, string? companyId, string? userId, string? tenant, int errorCode,
        string errorName, string? errorMessage);
}
