using System.Net;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using AmazonServiceException = Amazon.Runtime.AmazonServiceException;

namespace MsgHatch.Channels.Email.AmazonSes;

/// <summary>
/// The Amazon SES implementation of <see cref="IEmailClient"/>, on the SES API version 2. It converts each exception of
/// the AWS SDK into a <see cref="Failure"/>, and does not throw (section 4.12). An error message names only the exception
/// type, because the text of an SES exception can contain an address. An error has the wait that SES asked for in its
/// response as <see cref="Failure.RetryAfter"/>, or no wait when the response gives none (D306).
/// </summary>
public sealed class AmazonSimpleEmailServiceClient : IEmailClient
{
    private readonly IAmazonSimpleEmailServiceV2 _ses;

    private readonly IOptions<AmazonSesOptions> _options;

    /// <summary>Creates the client. Only the setup method of the package calls it.</summary>
    /// <param name="ses">The SES client of the AWS SDK.</param>
    /// <param name="options">The settings.</param>
    /// <param name="logger">The logger of the account errors, or null for no log.</param>
    /// <param name="classifiers">
    /// The exception classifiers of the host (D141). The client asks them before its built-in mapping. Null means none.
    /// </param>
    internal AmazonSimpleEmailServiceClient(
        IAmazonSimpleEmailServiceV2 ses,
        IOptions<AmazonSesOptions> options,
        ILogger<AmazonSimpleEmailServiceClient>? logger = null,
        IEnumerable<IExceptionClassifier<AmazonSimpleEmailServiceClient>>? classifiers = null)
    {
        _ses = ses;
        _options = options;
        _logger = logger ?? NullLogger<AmazonSimpleEmailServiceClient>.Instance;
        _classifiers = [.. classifiers ?? []];
    }

    private readonly IExceptionClassifier<AmazonSimpleEmailServiceClient>[] _classifiers;

    /// <summary>The name of the email tag that holds the outgoing message id.</summary>
    public const string MessageIdTag = "msghatch-id";

    private const string _utf8 = "UTF-8";

    private readonly ILogger _logger;

    private string? _senderAddress;

    /// <summary>The sender address of the options, built at the first email and then kept (G-17 of D385).</summary>
    private string SenderAddress => _senderAddress ??= _options.Value.SenderAddress;

    /// <inheritdoc />
    public async ValueTask<FailureOr<PublishReceipt>> SendAsync(
        Guid messageId, EmailMessage message, IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(attachments);
        try
        {
            var files = attachments.Count == 0 ? null : await AttachmentsOfAsync(attachments, ct);
            var response = await _ses.SendEmailAsync(RequestOf(messageId, message, files), ct);
            return new PublishReceipt(response.MessageId);
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct, messageId);
        }
    }

    /// <summary>
    /// Reads the account of SES. SES refuses each email of an account with <c>SendingEnabled</c> false, so the channel
    /// must stay down (D106). The credentials need the IAM action <c>ses:GetAccount</c>: with no such permission, SES
    /// gives 403, and the channel stays down (G-3 of D385).
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null when SES accepts emails, else the error.</returns>
    public async ValueTask<Failure?> CheckHealthAsync(CancellationToken ct)
    {
        try
        {
            var account = await _ses.GetAccountAsync(new GetAccountRequest(), ct);
            return account.SendingEnabled is false
                ? new Failure(FailureTypes.Unavailable, "Amazon SES: sending is disabled for the account, so SES refuses each email. An administrator must enable sending for the account in SES.")
                : null;
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    private SendEmailRequest RequestOf(Guid messageId, EmailMessage message, List<Attachment>? files) => new()
    {
        FromEmailAddress = message.From is { } from ? SesAddresses.Of(from) : SenderAddress,
        Destination = new Destination
        {
            ToAddresses = SesAddresses.Of(message.To), CcAddresses = SesAddresses.Of(message.Cc), BccAddresses = SesAddresses.Of(message.Bcc),
        },
        ReplyToAddresses = SesAddresses.Of(message.ReplyTo),
        Content = new EmailContent
        {
            Simple = new Message
            {
                Subject = Utf8ContentOf(message.Subject),
                Body = new Body { Html = Utf8ContentOf(message.HtmlBody), Text = Utf8ContentOf(message.TextBody) },
                Attachments = files,
            },
        },
        EmailTags = [new MessageTag { Name = MessageIdTag, Value = messageId.ToString() }],
    };

    /// <summary>The attachments of the simple content of SES, which builds the MIME message, with a copy of each stream (D611).</summary>
    private static async Task<List<Attachment>> AttachmentsOfAsync(IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct)
    {
        var files = new List<Attachment>(attachments.Count);
        foreach (var attachment in attachments)
        {
            var content = new MemoryStream();
            await attachment.Content.CopyToAsync(content, ct);
            content.Position = 0;
            files.Add(new Attachment
            {
                FileName = attachment.FileName,
                ContentType = attachment.ContentType,
                ContentDisposition = AttachmentContentDisposition.ATTACHMENT,
                RawContent = content,
            });
        }

        return files;
    }

    private static Content? Utf8ContentOf(string? text) => text is null ? null : new Content { Data = text, Charset = _utf8 };

    private Failure ErrorOf(Exception exception, CancellationToken ct, Guid? messageId = null) => exception switch
    {
        OperationCanceledException when ct.IsCancellationRequested => new Failure(FailureTypes.OperationCancelled),
        _ when _classifiers.Classify(exception) is { } type => SesError(type, exception),
        TooManyRequestsException or LimitExceededException => SesError(FailureTypes.RateLimited, exception),
        AmazonServiceException refused when AwsCredentialFailures.IsRefused(refused) => RefusedCredentialsErrorOf(refused),
        _ when AwsCredentialFailures.IsSourceFailure(exception) => CredentialSourceErrorOf(exception),
        SendingPausedException or AccountSuspendedException
            or AmazonServiceException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => AccountErrorOf(exception),
        HttpRequestException or AmazonServiceException { StatusCode: >= HttpStatusCode.InternalServerError } =>
            SesError(FailureTypes.Unavailable, exception),
        MailFromDomainNotVerifiedException when messageId is { } id => SenderDomainErrorOf(id, exception),
        MessageRejectedException or BadRequestException or MailFromDomainNotVerifiedException or NotFoundException =>
            SesError(FailureTypes.Rejected, exception),
        _ => SesError(FailureTypes.Exception, exception),
    };

    /// <summary>
    /// The error of credentials that AWS refused (D446). The reason of the log record is the error code of AWS, for
    /// example <c>UnrecognizedClientException</c> (D450).
    /// </summary>
    private Failure RefusedCredentialsErrorOf(AmazonServiceException exception)
    {
        _logger.CredentialsRefused(exception.ErrorCode);
        return SesError(FailureTypes.Unauthenticated, exception);
    }

    /// <summary>
    /// The error of a credential source of the AWS SDK that gave no credentials (D449). The reason of the log record is the
    /// name of the exception type, because the text of the exception names profiles and files of the machine (D450).
    /// </summary>
    private Failure CredentialSourceErrorOf(Exception exception)
    {
        var reason = exception.GetType().Name;
        _logger.CredentialsUnavailable(reason);
        return SesError(FailureTypes.CredentialsUnavailable, exception);
    }

    /// <summary>
    /// The error of an account that SES does not let send: a paused or suspended account, or a 401 or 403 of missing
    /// permissions (G-3 of D385, D447). The reason of the log record is the error code of AWS, for example <c>AccessDeniedException</c>, or
    /// else the name of the exception type.
    /// </summary>
    private Failure AccountErrorOf(Exception exception)
    {
        var reason = exception is AmazonServiceException { ErrorCode: { Length: > 0 } code } ? code : exception.GetType().Name;
        _logger.AccountCannotSend(reason);
        return SesError(FailureTypes.Unavailable, exception);
    }

    /// <summary>
    /// The error of a sender domain that SES does not accept: the message stays pending until an administrator acts (D578).
    /// The reason of the log record is the name of the exception type, because its text names the domain.
    /// </summary>
    private Failure SenderDomainErrorOf(Guid messageId, Exception exception)
    {
        var reason = exception.GetType().Name;
        _logger.SenderDomainNotVerified(messageId, reason);
        return SesError(FailureTypes.Unavailable, exception);
    }

    private static Failure SesError(FailureType type, Exception exception) =>
        new(type, $"Amazon SES: {exception.GetType().Name}", exception) { RetryAfter = AwsRetryAfter.Of(exception) };
}
