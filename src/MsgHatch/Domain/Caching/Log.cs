using Microsoft.Extensions.Logging;

namespace MsgHatch.Domain.Caching;

/// <summary>
/// The log events of the cache of the stored tenants, with the event ids 2931 to 2934 of the registry administration (section 4.16).
/// No event holds a cache key. An event holds the tenant id of a call for one tenant, and null for a call for the whole list.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 2931, Level = LogLevel.Warning,
        Message = "Tenant cache backend {Operation} for the tenant {TenantId} failed: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void TenantCacheBackendFailed(
        this ILogger logger, string operation, string? tenantId, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(EventId = 2932, Level = LogLevel.Debug, Message = "Tenant cache hit for the list of {TenantCount} tenants")]
    public static partial void TenantCacheHit(this ILogger logger, int tenantCount);

    [LoggerMessage(EventId = 2933, Level = LogLevel.Debug, Message = "Tenant cache miss for the list, and the store gave {TenantCount} tenants")]
    public static partial void TenantCacheMiss(this ILogger logger, int tenantCount);

    [LoggerMessage(EventId = 2934, Level = LogLevel.Debug, Message = "Tenant cache lookup of the tenant {TenantId} gave {Result}")]
    public static partial void TenantCacheLookup(this ILogger logger, string tenantId, string result);
}
