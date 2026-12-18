using Microsoft.Extensions.Logging;

namespace MsgHatch.Domain.Attachments;

/// <summary>
/// The log events of the attachment store, with the event ids 3700 to 3799 (section 4.16). A key holds only a day, a
/// tenant folder, and a hash, and never a file name.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 3700, Level = LogLevel.Debug,
        Message = "Attachment store saved {ByteCount} bytes of the tenant {TenantId} as {AttachmentKey} in {ElapsedMs} ms")]
    public static partial void SaveSucceeded(this ILogger logger, string? tenantId, int byteCount, string attachmentKey, double elapsedMs);

    [LoggerMessage(
        EventId = 3701,
        Message = "Attachment store save of {ByteCount} bytes of the tenant {TenantId} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void SaveFailed(
        this ILogger logger, LogLevel level, string? tenantId, int byteCount, double elapsedMs, int errorCode, string errorName, string? errorMessage,
        Exception? exception);

    [LoggerMessage(
        EventId = 3702, Level = LogLevel.Debug,
        Message = "Attachment store opened {AttachmentKey} in {ElapsedMs} ms")]
    public static partial void OpenReadSucceeded(this ILogger logger, string attachmentKey, double elapsedMs);

    [LoggerMessage(
        EventId = 3703,
        Message = "Attachment store open of {AttachmentKey} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void OpenReadFailed(
        this ILogger logger, LogLevel level, string attachmentKey, double elapsedMs, int errorCode, string errorName, string? errorMessage,
        Exception? exception);

    [LoggerMessage(
        EventId = 3704, Level = LogLevel.Information,
        Message = "Attachment store purge before {CutoffUtc} deleted {DayCount} day folders in {ElapsedMs} ms")]
    public static partial void PurgeSucceeded(this ILogger logger, DateTime cutoffUtc, int dayCount, double elapsedMs);

    [LoggerMessage(
        EventId = 3705,
        Message = "Attachment store purge before {CutoffUtc} failed after {ElapsedMs} ms: {ErrorCode} {ErrorName} {ErrorMessage}")]
    public static partial void PurgeFailed(
        this ILogger logger, LogLevel level, DateTime cutoffUtc, double elapsedMs, int errorCode, string errorName, string? errorMessage,
        Exception? exception);
}
