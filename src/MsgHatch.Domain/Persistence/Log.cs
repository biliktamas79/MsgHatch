using Microsoft.Extensions.Logging;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// The log events of the persistence, with the event ids 1500 to 1599, and of the tenant registry store, with the event ids
/// 2919 to 2924 of the registry administration (section 4.16).
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1500, Level = LogLevel.Debug,
        Message = "Tenant source GetTenantsAsync gave {TenantCount} tenants in {ElapsedMs} ms")]
    public static partial void TenantsRead(this ILogger logger, int tenantCount, double elapsedMs);

    [LoggerMessage(
        EventId = 1501,
        Message = "Tenant source GetTenantsAsync failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void TenantsReadFailed(
        this ILogger logger, LogLevel level, double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1502,
        Message = "Claim of the store of the tenant {TenantId} for {Channel} failed, and the claim skips it: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void TenantClaimFailed(
        this ILogger logger, LogLevel level, string tenantId, string? channel, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1503, Level = LogLevel.Debug,
        Message = "Tenant source ContainsAsync gave {Found} for the tenant {TenantId} in {ElapsedMs} ms")]
    public static partial void TenantLookedUp(this ILogger logger, string tenantId, bool found, double elapsedMs);

    [LoggerMessage(
        EventId = 1504,
        Message = "Tenant source ContainsAsync failed for the tenant {TenantId} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void TenantLookupFailed(
        this ILogger logger, LogLevel level, string tenantId, double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1505,
        Message = "Health check of the store of the tenant {TenantId} failed: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void TenantStoreCheckFailed(
        this ILogger logger, LogLevel level, string tenantId, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 1506, Level = LogLevel.Information,
        Message = "Health check of the store of the tenant {TenantId} passes again")]
    public static partial void TenantStoreCheckPassed(this ILogger logger, string tenantId);

    [LoggerMessage(
        EventId = 2919, Level = LogLevel.Debug,
        Message = "Tenant registry store GetTenantsAsync gave {TenantCount} tenants in {ElapsedMs} ms")]
    public static partial void TenantRegistryRead(this ILogger logger, int tenantCount, double elapsedMs);

    [LoggerMessage(
        EventId = 2920,
        Message = "Tenant registry store GetTenantsAsync failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void TenantRegistryReadFailed(
        this ILogger logger, LogLevel level, double elapsedMs, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 2921, Level = LogLevel.Debug,
        Message = "Tenant registry store GetTenantAsync gave {Found} for the tenant {TenantId} in {ElapsedMs} ms")]
    public static partial void TenantRegistryLookedUp(this ILogger logger, string tenantId, bool found, double elapsedMs);

    [LoggerMessage(
        EventId = 2922,
        Message = "Tenant registry store GetTenantAsync failed for the tenant {TenantId} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void TenantRegistryLookupFailed(
        this ILogger logger, LogLevel level, string tenantId, double elapsedMs, int errorCode, string errorName, string? errorMessage, Exception? exception);

    [LoggerMessage(
        EventId = 2923, Level = LogLevel.Debug,
        Message = "Tenant registry store {Operation} of the tenant {TenantId} with the revision {Revision} completed in {ElapsedMs} ms")]
    public static partial void TenantRegistryChanged(this ILogger logger, string operation, string tenantId, int? revision, double elapsedMs);

    [LoggerMessage(
        EventId = 2924,
        Message = "Tenant registry store {Operation} of the tenant {TenantId} with the revision {Revision} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void TenantRegistryChangeFailed(
        this ILogger logger, LogLevel level, string operation, string tenantId, int? revision, double elapsedMs, int errorCode, string errorName,
        string? errorMessage, Exception? exception);
}
