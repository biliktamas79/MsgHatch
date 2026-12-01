using Microsoft.Extensions.Logging;

namespace MsgHatch.Subscriptions.Traffic;

/// <summary>
/// The log events of the company of a traffic row, with event ids of the subscriptions area 1100 to 1199 (section 4.16).
/// No event holds a user id, a company id, or an address (D37).
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1138, Level = LogLevel.Warning,
        Message = "Traffic could not read the company of a user of tenant {Tenant}: {ErrorCode} {ErrorName}")]
    public static partial void TrafficCompanyLookupFailed(this ILogger logger, string? tenant, int errorCode, string errorName, Exception? exception);
}
