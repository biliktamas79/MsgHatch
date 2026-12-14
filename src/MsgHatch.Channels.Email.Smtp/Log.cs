using Microsoft.Extensions.Logging;

namespace MsgHatch.Channels.Email.Smtp;

/// <summary>
/// The log events of the SMTP client, with the event ids 3500 to 3599 (section 4.16). An event never holds an address, the
/// user name, the password, or a token (D37).
/// </summary>
internal static partial class Log
{
    [LoggerMessage(
        EventId = 3500, Level = LogLevel.Critical,
        Message = "The SMTP server refuses the login of the account: {Status} {Reason}. An administrator must act.")]
    public static partial void AuthenticationFailed(this ILogger logger, int? status, string reason);

    [LoggerMessage(
        EventId = 3501, Level = LogLevel.Critical,
        Message = "TLS of the SMTP connection failed: {Reason}. An administrator must act.")]
    public static partial void TlsFailed(this ILogger logger, string reason);

    [LoggerMessage(
        EventId = 3502, Level = LogLevel.Critical,
        Message = "The access token source of the SMTP client gave no token: {Reason}. An administrator must act.")]
    public static partial void TokenSourceFailed(this ILogger logger, string reason);

    [LoggerMessage(
        EventId = 3503, Level = LogLevel.Critical,
        Message = "The SMTP server refuses the sender of the outgoing message {OutgoingMessageId}: {Status}. An administrator must act.")]
    public static partial void SenderRefused(this ILogger logger, Guid outgoingMessageId, int status);
}
