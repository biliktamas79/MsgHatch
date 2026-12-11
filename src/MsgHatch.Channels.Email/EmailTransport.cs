using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The transport of the email channel (D129). It sends the <see cref="EmailMessage"/> of each outgoing message through
/// <see cref="IEmailClient"/>. A redirect address replaces the recipients, and removes the copies. It keeps the
/// Reply-To addresses (section 4.8, D353). A redirect address that is not an <see cref="EmailAddress"/> gives
/// <see cref="FailureTypes.ValidationFailed"/> for the send (D389).
/// </summary>
/// <param name="client">The email client.</param>
internal sealed class EmailTransport(IEmailClient client) : ITransport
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
            return client.SendAsync(message.Delivery.Id, email, ct);
        }

        var redirect = EmailAddress.Create(redirectTo);
        return redirect.IsFailure
            ? ValueTask.FromResult<FailureOr<PublishReceipt>>(
                new Failure(
                    FailureTypes.ValidationFailed,
                    $"RedirectTo of the test delivery options must be an email address for the email channel. {redirect.Failure.Message}"))
            : client.SendAsync(message.Delivery.Id, Redirected(email, redirect.Value), ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => client.CheckHealthAsync(ct);

    private static EmailMessage Redirected(EmailMessage email, EmailAddress redirectTo) => email with { To = [redirectTo], Cc = null, Bcc = null };
}
