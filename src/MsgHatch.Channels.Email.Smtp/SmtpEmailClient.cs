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
/// one SMTP server, and converts each failure into a <see cref="Failure"/>, and does not throw (section 4.12). The header
/// Message-ID of an email is <c>&lt;{outgoing message id}@{domain of the sender}&gt;</c>, so each try of one message
/// has the same Message-ID (D409). The message of an error has only the status code and the error code of MailKit, or
/// the name of the exception type, because the text of a reply can contain an address (D407). The client keeps its
/// connections open for the next send, at most <see cref="SmtpOptions.MaxConnections"/>, and closes a connection with no
/// send for <see cref="SmtpOptions.IdleTimeout"/> (D406). Its dispose closes each idle connection. With a token source, it
/// logs in with XOAUTH2 and a token of the source for each new connection (D408).
/// </summary>
public sealed class SmtpEmailClient : IEmailClient, IDisposable, IAsyncDisposable
{
    private readonly IOptions<SmtpOptions> _options;

    private readonly ISmtpAccessTokenSource? _tokenSource;

    /// <summary>Creates the client. Only the setup method of the package calls it.</summary>
    /// <param name="options">The settings.</param>
    /// <param name="logger">The logger of the failed logins and the failed TLS, or null for no log.</param>
    /// <param name="classifiers">
    /// The exception classifiers of the host (D141). The client asks them after a cancelled token and before its built-in
    /// mapping. Null means none.
    /// </param>
    /// <param name="timeProvider">The clock of the idle time of a connection, or null for the system clock.</param>
    /// <param name="tokenSource">
    /// The source of the access token of the login with XOAUTH2 (D408), or null for a login with the password or no login.
    /// </param>
    internal SmtpEmailClient(
        IOptions<SmtpOptions> options,
        ILogger<SmtpEmailClient>? logger = null,
        IEnumerable<IExceptionClassifier<SmtpEmailClient>>? classifiers = null,
        TimeProvider? timeProvider = null,
        ISmtpAccessTokenSource? tokenSource = null)
    {
        _options = options;
        _logger = logger ?? NullLogger<SmtpEmailClient>.Instance;
        _classifiers = [.. classifiers ?? []];
        _timeProvider = timeProvider ?? TimeProvider.System;
        _tokenSource = tokenSource;
    }

    private readonly IExceptionClassifier<SmtpEmailClient>[] _classifiers;
    private readonly ILogger _logger;
    private readonly TimeProvider _timeProvider;
    private SmtpConnectionPool? _pool;
    private MailboxAddress? _sender;

    private SmtpOptions Options => _options.Value;

    private SmtpConnectionPool Pool => LazyInitializer.EnsureInitialized(ref _pool, NewPool);

    /// <inheritdoc />
    public async ValueTask<FailureOr<PublishReceipt>> SendAsync(
        Guid messageId, EmailMessage message, IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(attachments);
        try
        {
            using var email = EmailOf(messageId, message, attachments, ct);
            var sent = await Pool.UseAsync(ConnectAsync, (connection, token) => connection.SendAsync(email, token), ct);
            if (sent.IsFailure)
            {
                return sent.Failure!;
            }

            return SmtpReplies.ReceiptOf(sent.Value.ResponseText);
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct, messageId);
        }
    }

    /// <summary>Takes a connection of the pool or opens one, and sends NOOP. A reply 250 gives null.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// Null when the server accepts commands. Else <see cref="FailureTypes.Unauthenticated"/> for a refused login,
    /// <see cref="FailureTypes.CredentialsUnavailable"/> for a failed token source (D440), or <see cref="FailureTypes.Unavailable"/>.
    /// </returns>
    public async ValueTask<Failure?> CheckHealthAsync(CancellationToken ct)
    {
        try
        {
            var noop = await Pool.UseAsync(ConnectAsync, static async (connection, token) =>
            {
                await connection.NoOpAsync(token);
                return true;
            }, ct);
            return noop.Failure;
        }
        catch (Exception exception)
        {
            var error = ErrorOf(exception, ct);
            return error.Type == FailureTypes.OperationCancelled || error.Type == FailureTypes.Unauthenticated ? error : error with { Type = FailureTypes.Unavailable };
        }
    }

    /// <summary>
    /// Closes each idle connection with QUIT, and waits at most <see cref="SmtpOptions.Timeout"/> for each reply. A connection
    /// that a send uses closes with QUIT at the end of the send. A second dispose has no effect.
    /// </summary>
    public void Dispose() => _pool?.Dispose();

    /// <summary>
    /// Closes each idle connection with QUIT. A connection that a send uses closes with QUIT at the end of the send. A second
    /// dispose has no effect.
    /// </summary>
    /// <returns>A task that completes when each idle connection is closed.</returns>
    public ValueTask DisposeAsync() => _pool?.DisposeAsync() ?? ValueTask.CompletedTask;

    private SmtpConnectionPool NewPool() => new(Options.MaxConnections, Options.IdleTimeout, _timeProvider);

    private async Task<FailureOr<SmtpClient>> ConnectAsync(CancellationToken ct)
    {
        var accessToken = await AccessTokenAsync(ct);
        if (accessToken.IsFailure)
        {
            return accessToken.Failure!;
        }

        var connection = new SmtpClient { Timeout = (int)Options.Timeout.TotalMilliseconds };
        try
        {
            if (Options.ServerCertificateThumbprint is { } thumbprint)
            {
                connection.ServerCertificateValidationCallback = (_, certificate, _, errors) => errors == SslPolicyErrors.None || HasThumbprint(certificate, thumbprint);
            }

            await connection.ConnectAsync(Options.Host, Options.Port!.Value, SocketOptionsOf(Options.Tls), ct);
            try
            {
                await LogInAsync(connection, accessToken.Value, ct);
            }
            catch (NotSupportedException exception)
            {
                connection.Dispose();
                return LoginStepErrorOf(exception);
            }

            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private async ValueTask<FailureOr<string?>> AccessTokenAsync(CancellationToken ct)
    {
        if (_tokenSource is null)
        {
            return (string?)null;
        }

        try
        {
            var accessToken = await _tokenSource.GetAccessTokenAsync(ct);
            if (accessToken.IsFailure)
            {
                return TokenSourceError(accessToken.Failure!.Type.Name, accessToken.Failure.Exception);
            }

            return accessToken.Value;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return _classifiers.Classify(exception) is { } type
                ? new Failure(type, MessageOf(exception), exception)
                : TokenSourceError(exception.GetType().Name, exception);
        }
    }

    private Task LogInAsync(SmtpClient connection, string? accessToken, CancellationToken ct) => (Options.UserName, Options.Password, accessToken) switch
    {
        ({ } userName, _, { } token) => connection.AuthenticateAsync(new SaslMechanismOAuth2(userName, token), ct),
        ({ } userName, { } password, null) => connection.AuthenticateAsync(userName, password, ct),
        _ => Task.CompletedTask,
    };

    private static SecureSocketOptions SocketOptionsOf(SmtpTls tls) => tls switch
    {
        SmtpTls.Implicit => SecureSocketOptions.SslOnConnect,
        SmtpTls.None => SecureSocketOptions.None,
        _ => SecureSocketOptions.StartTls,
    };

    private static bool HasThumbprint(X509Certificate? certificate, string thumbprint) =>
        certificate is not null && string.Equals(certificate.GetCertHashString(HashAlgorithmName.SHA256), thumbprint, StringComparison.OrdinalIgnoreCase);

    private MimeMessage EmailOf(Guid messageId, EmailMessage message, IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct)
    {
        var from = message.From is { } address ? MailboxOf(address) : _sender ??= MailboxAddress.Parse(Options.SenderAddress);
        var email = new MimeMessage { Subject = message.Subject, MessageId = $"{messageId:D}@{DomainOf(from)}" };
        email.From.Add(from);
        email.To.AddRange(message.To.Select(MailboxOf));
        email.Cc.AddRange((message.Cc ?? []).Select(MailboxOf));
        email.Bcc.AddRange((message.Bcc ?? []).Select(MailboxOf));
        email.ReplyTo.AddRange((message.ReplyTo ?? []).Select(MailboxOf));
        var body = new BodyBuilder { TextBody = message.TextBody, HtmlBody = message.HtmlBody };
        foreach (var attachment in attachments)
        {
            body.Attachments.Add(attachment.FileName, attachment.Content, MimeKit.ContentType.Parse(attachment.ContentType), ct);
        }

        email.Body = body.ToMessageBody();
        return email;
    }

    private static MailboxAddress MailboxOf(EmailAddress address) => new(address.Name, address.Address);

    private static string DomainOf(MailboxAddress address) => new IdnMapping().GetAscii(address.Domain);

    private Failure ErrorOf(Exception exception, CancellationToken ct, Guid? messageId = null) => exception switch
    {
        OperationCanceledException when ct.IsCancellationRequested => new Failure(FailureTypes.OperationCancelled),
        _ when _classifiers.Classify(exception) is { } type => new Failure(type, MessageOf(exception), exception),
        AuthenticationException or SmtpServiceNotAuthenticatedException => LoginError(exception, status: null),
        SmtpCommandException command when IsARefusedLogin(command.StatusCode) => LoginError(exception, (int)command.StatusCode),
        SslHandshakeException or NotSupportedException => TlsError(exception),
        SmtpCommandException { StatusCode: < (SmtpStatusCode)500 } => new Failure(FailureTypes.Unavailable, MessageOf(exception), exception),
        SmtpCommandException { ErrorCode: SmtpErrorCode.SenderNotAccepted, StatusCode: (SmtpStatusCode)550 or (SmtpStatusCode)551 or (SmtpStatusCode)553 or (SmtpStatusCode)554 } command
            when messageId is { } id => SenderError(id, command),
        SmtpCommandException => new Failure(FailureTypes.Rejected, MessageOf(exception), exception),
        SmtpProtocolException or IOException or TimeoutException or ServiceNotConnectedException or System.Net.Sockets.SocketException =>
            new Failure(FailureTypes.Unavailable, MessageOf(exception), exception),
        _ => new Failure(FailureTypes.Exception, MessageOf(exception), exception),
    };

    private static bool IsARefusedLogin(SmtpStatusCode status) =>
        status is SmtpStatusCode.AuthenticationRequired or (SmtpStatusCode)534 or SmtpStatusCode.AuthenticationInvalidCredentials or (SmtpStatusCode)538;

    private Failure LoginError(Exception exception, int? status)
    {
        var reason = exception is SmtpCommandException command ? command.ErrorCode.ToString() : exception.GetType().Name;
        _logger.AuthenticationFailed(status, reason);
        return new Failure(FailureTypes.Unauthenticated, MessageOf(exception), exception);
    }

    /// <summary>
    /// MailKit throws <see cref="NotSupportedException"/> in the login step when the server offers no authentication or not
    /// the mechanism, so it is a failure of the login setup and not of TLS (D581).
    /// </summary>
    private Failure LoginStepErrorOf(NotSupportedException exception) =>
        _classifiers.Classify(exception) is { } type ? new Failure(type, MessageOf(exception), exception) : LoginError(exception, status: null);

    private Failure SenderError(Guid messageId, SmtpCommandException exception)
    {
        _logger.SenderRefused(messageId, (int)exception.StatusCode);
        return new Failure(FailureTypes.Unavailable, MessageOf(exception), exception);
    }

    private Failure TokenSourceError(string cause, Exception? exception)
    {
        _logger.TokenSourceFailed(cause);
        return new Failure(FailureTypes.CredentialsUnavailable, $"SMTP: {nameof(ISmtpAccessTokenSource)} {cause}", exception);
    }

    private Failure TlsError(Exception exception)
    {
        var reason = exception.GetType().Name;
        _logger.TlsFailed(reason);
        return new Failure(FailureTypes.Unavailable, MessageOf(exception), exception);
    }

    private static string MessageOf(Exception exception) => exception is SmtpCommandException command
        ? string.Create(CultureInfo.InvariantCulture, $"SMTP: {(int)command.StatusCode} {command.ErrorCode}")
        : $"SMTP: {exception.GetType().Name}";
}
