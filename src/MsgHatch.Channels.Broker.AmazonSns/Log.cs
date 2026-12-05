using Microsoft.Extensions.Logging;

namespace MsgHatch.Channels.Broker.AmazonSns;

/// <summary>The log events of the Amazon SNS broker client, with event ids of the broker area 2300 to 2399 (section 4.16).</summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 2310, Level = LogLevel.Critical,
        Message = "Amazon SNS refuses the messages of a topic: {Reason}. An administrator must act.")]
    public static partial void TopicCannotReceive(this ILogger logger, string reason);

    [LoggerMessage(
        EventId = 2311, Level = LogLevel.Critical,
        Message = "Amazon SNS refuses the credentials of the AWS SDK: {Reason}. An administrator must act.")]
    public static partial void CredentialsRefused(this ILogger logger, string reason);

    [LoggerMessage(
        EventId = 2312, Level = LogLevel.Critical,
        Message = "The AWS SDK has no credentials for Amazon SNS: {Reason}. An administrator must act.")]
    public static partial void CredentialsUnavailable(this ILogger logger, string reason);
}
