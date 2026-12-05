using Microsoft.Extensions.Logging;

namespace MsgHatch.Inbound.MassTransit;

/// <summary>The log events of the inbound MassTransit adapter, with the event ids 3600 to 3699 (section 4.16, D422).</summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 3600, Level = LogLevel.Error,
        Message = "A MassTransit message of the event type {EventType} has no message id, so MsgHatch cannot find a second delivery of it, and the adapter fails the consume")]
    public static partial void MessageIdMissing(this ILogger logger, string eventType);

    [LoggerMessage(
        EventId = 3601, Level = LogLevel.Error,
        Message = "The header {Header} of the MassTransit message {MessageId} of the event type {EventType} is not valid, so the adapter fails the consume")]
    public static partial void HeaderInvalid(this ILogger logger, Guid messageId, string eventType, string header);
}
