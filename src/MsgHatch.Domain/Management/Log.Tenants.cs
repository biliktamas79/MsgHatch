using Microsoft.Extensions.Logging;

namespace MsgHatch.Domain.Management;

/// <summary>The log events of the tenant queries and commands, with the event ids 2925 to 2930 of the registry area (section 4.16, D394).</summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 2925, Level = LogLevel.Debug,
        Message = "Tenant queries of tenant {Tenant} listed {Count} tenants in {ElapsedMs} ms")]
    public static partial void GetTenantsSucceeded(this ILogger logger, int count, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2926,
        Message = "Tenant queries of tenant {Tenant} failed to list the tenants after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetTenantsFailed(
        this ILogger logger, LogLevel level, string? tenant, double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 2927, Level = LogLevel.Debug,
        Message = "Tenant queries of tenant {Tenant} read the tenant {Entry} with the revision {Revision} in {ElapsedMs} ms")]
    public static partial void GetTenantSucceeded(this ILogger logger, string? entry, int revision, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2928,
        Message = "Tenant queries of tenant {Tenant} failed to read the tenant {Entry} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void GetTenantFailed(
        this ILogger logger, LogLevel level, string? entry, string? tenant, double elapsedMs, int errorCode, string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 2929, Level = LogLevel.Information,
        Message = "Tenant commands of tenant {Tenant} completed {Operation} of the tenant {Entry} with the revision {Revision} in {ElapsedMs} ms")]
    public static partial void ChangeTenantSucceeded(
        this ILogger logger, string operation, string? entry, int? revision, string? tenant, double elapsedMs);

    [LoggerMessage(
        EventId = 2930,
        Message = "Tenant commands of tenant {Tenant} failed {Operation} of the tenant {Entry} with the revision {Revision} after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void ChangeTenantFailed(
        this ILogger logger, LogLevel level, string operation, string? entry, int? revision, string? tenant, double elapsedMs, int errorCode,
        string errorName, string? errorMessage);
}
