using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The transport of the email channel (D129). It sends the <see cref="EmailMessage"/> of each outgoing message through
/// <see cref="IEmailClient"/>. A redirect address replaces the recipients, and removes the copies. It keeps the
/// Reply-To addresses and the attachments (section 4.8, D353). A redirect address that is not an <see cref="EmailAddress"/>
/// gives <see cref="FailureTypes.ValidationFailed"/> for the send (D389). It opens the file of each attachment before the
/// send, and disposes each stream after the send, also after an error (D611). An email with no attachment reads no file.
/// </summary>
/// <param name="client">The email client.</param>
/// <param name="attachments">The attachment store, or null for a host with no attachment store.</param>
internal sealed class EmailTransport(IEmailClient client, IAttachmentStore? attachments = null) : ITransport
{
    /// <inheritdoc />
    public ChannelId Channel => EmailChannel.Id;

    /// <inheritdoc />
    public ValueTask<FailureOr<PublishReceipt>> SendAsync(OutgoingMessage message, string? redirectTo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Content is not EmailMessage email)
        {
            return ValueTask.FromResult<FailureOr<PublishReceipt>>(
                new Failure(FailureTypes.ValidationFailed, $"The content of an email must be an {nameof(EmailMessage)}. It is {message.Content?.GetType().Name ?? "null"}."));
        }

        if (redirectTo is null)
        {
            return SendEmailAsync(message.Delivery.Id, email, ct);
        }

        var redirect = EmailAddress.Create(redirectTo);
        return redirect.IsFailure
            ? ValueTask.FromResult<FailureOr<PublishReceipt>>(
                new Failure(
                    FailureTypes.ValidationFailed,
                    $"RedirectTo of the test delivery options must be an email address for the email channel. {redirect.Failure.Message}"))
            : SendEmailAsync(message.Delivery.Id, Redirected(email, redirect.Value), ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => client.CheckHealthAsync(ct);

    private static EmailMessage Redirected(EmailMessage email, EmailAddress redirectTo) => email with { To = [redirectTo], Cc = null, Bcc = null };

    private ValueTask<FailureOr<PublishReceipt>> SendEmailAsync(Guid messageId, EmailMessage email, CancellationToken ct) =>
        email.Attachments is { Count: > 0 } files ? SendWithAttachmentsAsync(messageId, email, files, ct) : client.SendAsync(messageId, email, [], ct);

    private async ValueTask<FailureOr<PublishReceipt>> SendWithAttachmentsAsync(
        Guid messageId, EmailMessage email, IReadOnlyList<EmailAttachment> files, CancellationToken ct)
    {
        if (attachments is null)
        {
            return new Failure(
                FailureTypes.Unavailable,
                "An email with attachments needs an attachment store, but no setup method selects an IAttachmentStore. Call UseFileAttachmentStore of MsgHatch.Data.FileSystem with the folder of the process that composes the emails.");
        }

        var contents = new List<EmailAttachmentContent>(files.Count);
        try
        {
            for (var index = 0; index < files.Count; index++)
            {
                var file = files[index];
                var stream = await attachments.OpenReadAsync(file.Key, ct);
                if (stream.IsFailure)
                {
                    return stream.Failure;
                }

                contents.Add(new EmailAttachmentContent(file.FileName, file.ContentType, stream.Value));
                if (stream.Value.Length != file.Length)
                {
                    return new Failure(
                        FailureTypes.ValidationFailed,
                        $"The file of attachment {index + 1} of the email must have the length of the envelope, {file.Length} bytes. It has {stream.Value.Length} bytes.");
                }
            }

            return await client.SendAsync(messageId, email, contents, ct);
        }
        finally
        {
            foreach (var content in contents)
            {
                await content.Content.DisposeAsync();
            }
        }
    }
}
