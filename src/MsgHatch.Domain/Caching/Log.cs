using Microsoft.Extensions.Logging;

namespace MsgHatch.Domain.Caching;

/// <summary>
/// The log events of the cache of the stored tenants, with the event id 2931 of the registry administration (section 4.16).
/// No event holds a cache key or a tenant id.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 2931, Level = LogLevel.Warning,
        Message = "Tenant cache backend {Operation} failed: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void TenantCacheBackendFailed(this ILogger logger, string operation, int errorCode, string errorName, string? errorMessage);
}
