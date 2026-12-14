using Microsoft.Extensions.Logging;

namespace MsgHatch.Channels.Email.Resend;

/// <summary>The log events of the Resend client, with the event ids 3000 to 3099 (section 4.16).</summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 3000, Level = LogLevel.Critical,
        Message = "Resend refuses each email of the API key: HTTP {Status} {Reason}. An administrator must act.")]
    public static partial void ApiKeyCannotSend(this ILogger logger, int status, string? reason);

    [LoggerMessage(
        EventId = 3002, Level = LogLevel.Critical,
        Message = "Resend refuses the outgoing message {OutgoingMessageId} for the setup of the account: HTTP {Status} {Reason}. An administrator must act.")]
    public static partial void AccountRefusesTheEmail(this ILogger logger, Guid outgoingMessageId, int status, string? reason);

    [LoggerMessage(
        EventId = 3001, Level = LogLevel.Warning,
        Message = "Resend accepted the outgoing message {OutgoingMessageId} with the status {Status}, but its reply has no readable id: {ExceptionType}")]
    public static partial void UnreadableReplyOfASentEmail(this ILogger logger, Guid outgoingMessageId, int status, string exceptionType);
}
