using Microsoft.Extensions.Logging;

namespace MsgHatch.Subscriptions.Traffic;

/// <summary>
/// The log events of the company of a traffic row, with event ids of the subscriptions area 1100 to 1199 (section 4.16).
/// An event holds the meaningless ids of its fact (D37): the tenant and the user. No event holds an address.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1138, Level = LogLevel.Warning,
        Message = "Traffic could not read the company of the user {UserId} of tenant {Tenant}: {ErrorCode} {ErrorName}")]
    public static partial void TrafficCompanyLookupFailed(
        this ILogger logger, string userId, string? tenant, int errorCode, string errorName, Exception? exception);
}
