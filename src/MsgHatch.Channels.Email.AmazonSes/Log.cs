using Microsoft.Extensions.Logging;

namespace MsgHatch.Channels.Email.AmazonSes;

/// <summary>The log events of the Amazon SES client, with the event ids 2100 to 2199 (section 4.16).</summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 2100, Level = LogLevel.Critical,
        Message = "Amazon SES refuses each email of the account: {Reason}. An administrator must act.")]
    public static partial void AccountCannotSend(this ILogger logger, string reason);

    [LoggerMessage(
        EventId = 2101, Level = LogLevel.Critical,
        Message = "Amazon SES refuses the credentials of the AWS SDK: {Reason}. An administrator must act.")]
    public static partial void CredentialsRefused(this ILogger logger, string reason);

    [LoggerMessage(
        EventId = 2102, Level = LogLevel.Critical,
        Message = "The AWS SDK has no credentials for Amazon SES: {Reason}. An administrator must act.")]
    public static partial void CredentialsUnavailable(this ILogger logger, string reason);

    [LoggerMessage(
        EventId = 2103, Level = LogLevel.Critical,
        Message = "Amazon SES refuses the sender domain of the outgoing message {OutgoingMessageId}: {Reason}. An administrator must act.")]
    public static partial void SenderDomainNotVerified(this ILogger logger, Guid outgoingMessageId, string reason);
}
