using System.Globalization;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Smtp;

/// <summary>
/// The SMTP implementation of <see cref="IEmailClient"/>, on <c>SmtpClient</c> of MailKit (D403). It gives each email to
/// one SMTP server, and converts each failure into an <see cref="Error"/>, and does not throw (section 4.12). The header
/// Message-ID of an email is <c>&lt;{outgoing message id}@{domain of the sender}&gt;</c>, so each try of one message
/// has the same Message-ID (D409).
/// </summary>
/// <param name="options">The settings.</param>
public sealed class SmtpEmailClient(IOptions<SmtpOptions> options) : IEmailClient
{
    private MailboxAddress? _sender;

    private SmtpOptions Options => options.Value;

    /// <inheritdoc />
    public async ValueTask<ErrorOr<PublishReceipt>> SendAsync(Guid messageId, EmailMessage message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        try
        {
            using var email = EmailOf(messageId, message);
            using var connection = await ConnectAsync(ct);
            var sent = await connection.SendAsync(email, ct);
            await connection.DisconnectAsync(quit: true, ct);
            return SmtpReplies.ReceiptOf(sent.ResponseText);
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    /// <summary>Opens a connection, logs in, and sends NOOP. A reply 250 gives null.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null when the server accepts commands, else <see cref="Errors.Unavailable"/>.</returns>
    public async ValueTask<Error?> CheckHealthAsync(CancellationToken ct)
    {
        try
        {
            using var connection = await ConnectAsync(ct);
            await connection.NoOpAsync(ct);
            await connection.DisconnectAsync(quit: true, ct);
            return null;
        }
        catch (Exception exception)
        {
            var error = ErrorOf(exception, ct);
            return error.Type == Errors.OperationCancelled ? error : error with { Type = Errors.Unavailable };
        }
    }

    private async Task<SmtpClient> ConnectAsync(CancellationToken ct)
    {
        var connection = new SmtpClient { Timeout = (int)Options.Timeout.TotalMilliseconds };
        try
        {
            if (Options.ServerCertificateThumbprint is { } thumbprint)
            {
                connection.ServerCertificateValidationCallback = (_, certificate, _, errors) => errors == SslPolicyErrors.None || HasThumbprint(certificate, thumbprint);
            }

            await connection.ConnectAsync(Options.Host, Options.Port!.Value, SocketOptionsOf(Options.Tls), ct);
            if (Options is { UserName: { } userName, Password: { } password })
            {
                await connection.AuthenticateAsync(userName, password, ct);
            }

            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static SecureSocketOptions SocketOptionsOf(SmtpTls tls) => tls switch
    {
        SmtpTls.Implicit => SecureSocketOptions.SslOnConnect,
        SmtpTls.None => SecureSocketOptions.None,
        _ => SecureSocketOptions.StartTls,
    };

    private static bool HasThumbprint(X509Certificate? certificate, string thumbprint) =>
        certificate is not null && string.Equals(certificate.GetCertHashString(HashAlgorithmName.SHA256), thumbprint, StringComparison.OrdinalIgnoreCase);

    private MimeMessage EmailOf(Guid messageId, EmailMessage message)
    {
        var from = message.From is { } address ? MailboxOf(address) : _sender ??= MailboxAddress.Parse(Options.SenderAddress);
        var email = new MimeMessage { Subject = message.Subject, MessageId = $"{messageId:D}@{DomainOf(from)}" };
        email.From.Add(from);
        email.To.AddRange(message.To.Select(MailboxOf));
        email.Cc.AddRange((message.Cc ?? []).Select(MailboxOf));
        email.Bcc.AddRange((message.Bcc ?? []).Select(MailboxOf));
        email.ReplyTo.AddRange((message.ReplyTo ?? []).Select(MailboxOf));
        email.Body = new BodyBuilder { TextBody = message.TextBody, HtmlBody = message.HtmlBody }.ToMessageBody();
        return email;
    }

    private static MailboxAddress MailboxOf(EmailAddress address) => new(address.Name, address.Address);

    private static string DomainOf(MailboxAddress address) => new IdnMapping().GetAscii(address.Domain);

    private static Error ErrorOf(Exception exception, CancellationToken ct) => exception switch
    {
        OperationCanceledException when ct.IsCancellationRequested => new Error(Errors.OperationCancelled),
        SmtpCommandException { StatusCode: < (SmtpStatusCode)500 } command => SmtpError(Errors.Unavailable, command),
        SmtpCommandException command => SmtpError(Errors.Rejected, command),
        _ => new Error(Errors.Exception, $"SMTP: {exception.GetType().Name}", exception),
    };

    private static Error SmtpError(ErrorType type, SmtpCommandException exception) =>
        new(type, string.Create(CultureInfo.InvariantCulture, $"SMTP: {(int)exception.StatusCode} {exception.ErrorCode}"), exception);
}
