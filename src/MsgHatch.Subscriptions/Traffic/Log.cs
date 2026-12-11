using Microsoft.Extensions.Logging;

namespace MsgHatch.Subscriptions.Traffic;

/// <summary>
/// The log events of the company of a traffic row, with event ids of the subscriptions area 1100 to 1199 (section 4.16).
/// An event holds the meaningless ids of its fact (D37): the tenant, and the user of a read of one user. No event holds
/// an address.
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 1138, Level = LogLevel.Warning,
        Message = "Traffic could not read the companies of {UserCount} users of tenant {Tenant}: {ErrorCode} {ErrorName}. The user of a read of one user is {UserId}")]
    public static partial void TrafficCompanyLookupFailed(
        this ILogger logger, int userCount, string? userId, string? tenant, int errorCode, string errorName, Exception? exception);
}
