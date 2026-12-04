using System.Globalization;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Smtp;

/// <summary>
/// The SMTP implementation of <see cref="IEmailClient"/>, on <c>SmtpClient</c> of MailKit (D403). It gives each email to
/// one SMTP server, and converts each failure into an <see cref="Error"/>, and does not throw (section 4.12). The header
/// Message-ID of an email is <c>&lt;{outgoing message id}@{domain of the sender}&gt;</c>, so each try of one message
/// has the same Message-ID (D409). The message of an error has only the status code and the error code of MailKit, or
/// the name of the exception type, because the text of a reply can contain an address (D407).
/// </summary>
/// <param name="options">The settings.</param>
/// <param name="logger">The logger of the failed logins and the failed TLS, or null for no log.</param>
/// <param name="classifiers">
/// The exception classifiers of the host (D141). The client asks them after a cancelled token and before its built-in
/// mapping. Null means none.
/// </param>
public sealed class SmtpEmailClient(
    IOptions<SmtpOptions> options,
    ILogger<SmtpEmailClient>? logger = null,
    IEnumerable<IExceptionClassifier<SmtpEmailClient>>? classifiers = null)
    : IEmailClient
{
    private readonly IExceptionClassifier<SmtpEmailClient>[] _classifiers = [.. classifiers ?? []];
    private readonly ILogger _logger = logger ?? NullLogger<SmtpEmailClient>.Instance;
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

    private Error ErrorOf(Exception exception, CancellationToken ct) => exception switch
    {
        OperationCanceledException when ct.IsCancellationRequested => new Error(Errors.OperationCancelled),
        _ when _classifiers.Classify(exception) is { } type => new Error(type, MessageOf(exception), exception),
        AuthenticationException or SmtpServiceNotAuthenticatedException => LoginError(exception, status: null),
        SmtpCommandException command when IsARefusedLogin(command.StatusCode) => LoginError(exception, (int)command.StatusCode),
        SslHandshakeException or NotSupportedException => TlsError(exception),
        SmtpCommandException { StatusCode: < (SmtpStatusCode)500 } => new Error(Errors.Unavailable, MessageOf(exception), exception),
        SmtpCommandException => new Error(Errors.Rejected, MessageOf(exception), exception),
        SmtpProtocolException or IOException or TimeoutException or ServiceNotConnectedException or System.Net.Sockets.SocketException =>
            new Error(Errors.Unavailable, MessageOf(exception), exception),
        _ => new Error(Errors.Exception, MessageOf(exception), exception),
    };

    private static bool IsARefusedLogin(SmtpStatusCode status) =>
        status is SmtpStatusCode.AuthenticationRequired or (SmtpStatusCode)534 or SmtpStatusCode.AuthenticationInvalidCredentials or (SmtpStatusCode)538;

    private Error LoginError(Exception exception, int? status)
    {
        var reason = exception is SmtpCommandException command ? command.ErrorCode.ToString() : exception.GetType().Name;
        _logger.AuthenticationFailed(status, reason);
        return new Error(Errors.Unavailable, MessageOf(exception), exception);
    }

    private Error TlsError(Exception exception)
    {
        var reason = exception.GetType().Name;
        _logger.TlsFailed(reason);
        return new Error(Errors.Unavailable, MessageOf(exception), exception);
    }

    private static string MessageOf(Exception exception) => exception is SmtpCommandException command
        ? string.Create(CultureInfo.InvariantCulture, $"SMTP: {(int)command.StatusCode} {command.ErrorCode}")
        : $"SMTP: {exception.GetType().Name}";
}
