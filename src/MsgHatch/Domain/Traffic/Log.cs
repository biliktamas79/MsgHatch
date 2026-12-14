using Microsoft.Extensions.Logging;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The log events of the traffic monitoring, with the event ids 3400 to 3499 (section 4.16, D343). A count writes no record.
/// A closed second writes no record, unless the scope resolver gives another count than the targets (3406, D555), or
/// throws for the first time after a success or after the start (3407, D573).
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 3405, Level = LogLevel.Warning,
        Message = "Traffic counts stopped, because no take of the traffic monitor ran for {Seconds} s. Run ITrafficMonitor.RunAsync in the worker of the host")]
    public static partial void TrafficCountsStopped(this ILogger logger, int seconds);

    [LoggerMessage(
        EventId = 3400, Level = LogLevel.Information,
        Message = "Traffic monitor started, and keeps {HistorySeconds} s for each tenant")]
    public static partial void TrafficMonitorStarted(this ILogger logger, int historySeconds);

    [LoggerMessage(
        EventId = 3401, Level = LogLevel.Debug,
        Message = "Traffic {Operation} of tenant {Tenant} gave the count {Count} in {ElapsedMs} ms")]
    public static partial void ReadSucceeded(this ILogger logger, string operation, string? tenant, int count, double elapsedMs);

    [LoggerMessage(
        EventId = 3402,
        Message = "Traffic {Operation} of tenant {Tenant} and company {Company} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void OperationFailed(
        this ILogger logger, LogLevel level, string operation, string? tenant, string? company, double elapsedMs, int errorCode,
        string errorName, string? errorMessage);

    [LoggerMessage(
        EventId = 3403, Level = LogLevel.Debug,
        Message = "Traffic watch of tenant {Tenant} and company {Company} started")]
    public static partial void WatchStarted(this ILogger logger, string? tenant, string? company);

    [LoggerMessage(
        EventId = 3404, Level = LogLevel.Debug,
        Message = "Traffic watch of tenant {Tenant} and company {Company} ended after {Seconds} seconds in {ElapsedMs} ms")]
    public static partial void WatchEnded(this ILogger logger, string? tenant, string? company, int seconds, double elapsedMs);

    [LoggerMessage(
        EventId = 3406, Level = LogLevel.Warning,
        Message = "The traffic scope resolver gave {CompanyCount} companies for {TargetCount} targets of tenant {Tenant}. The tries of these targets count with no company")]
    public static partial void ScopeResolverGaveAnotherCount(this ILogger logger, string? tenant, int companyCount, int targetCount);

    [LoggerMessage(
        EventId = 3407, Level = LogLevel.Warning,
        Message = "The traffic scope resolver of tenant {Tenant} threw {ExceptionType} for {TargetCount} targets. The tries of these targets count with no company until a call succeeds")]
    public static partial void ScopeResolverFailed(this ILogger logger, string? tenant, int targetCount, string exceptionType);
}
