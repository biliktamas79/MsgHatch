using MsgHatch.Channels.Email;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace WolverineExample.Consumer.Channels;

/// <summary>
/// The email client of the example. It writes each email to the log, in place of an email provider, so the example
/// needs no SMTP server and no cloud account. A real provider client never logs an address or a text (D37).
/// </summary>
/// <param name="logger">The logger.</param>
public sealed class LogEmailClient(ILogger<LogEmailClient> logger) : IEmailClient
{
    /// <inheritdoc/>
    public ValueTask<FailureOr<PublishReceipt>> SendAsync(Guid messageId, EmailMessage message, IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        logger.EmailSent(messageId, string.Join(", ", message.To), message.Subject, message.TextBody ?? message.HtmlBody);
        return ValueTask.FromResult(FailureOr<PublishReceipt>.ForValue(new PublishReceipt($"log-{messageId}")));
    }

    /// <inheritdoc/>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);
}
