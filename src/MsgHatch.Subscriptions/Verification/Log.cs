using Microsoft.Extensions.Logging;

namespace MsgHatch.Subscriptions.Verification;

/// <summary>
/// The log events of the routing verifier, with event ids of the subscriptions area 1100 to 1199 (section 4.16). An event
/// holds the meaningless ids of its fact (D37): the tenant and the message type of the request. No event holds a row, the list
/// of the test users, or an address.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1136, Level = LogLevel.Debug,
        Message = "Routing verifier gave {CheckCount} checks of {MessageType}: {PassedCount} passed, {FailedCount} failed, and {SkippedCount} skipped, of tenant {Tenant} in {ElapsedMs} ms")]
    public static partial void VerifySucceeded(
        this ILogger logger, int checkCount, string? messageType, int passedCount, int failedCount, int skippedCount, string? tenant,
        double elapsedMs);

    [LoggerMessage(
        EventId = 1137,
        Message = "Routing verification of {MessageType} of tenant {Tenant} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void VerifyFailed(
        this ILogger logger, LogLevel level, string? messageType, string? tenant, double elapsedMs, int errorCode, string errorName,
        string? errorMessage);
}
