using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Resend;

/// <summary>
/// The Resend implementation of <see cref="IEmailClient"/>, on the REST API of Resend. It converts each error response
/// and each exception into a <see cref="Failure"/>, and does not throw (section 4.12). An error message names only the
/// HTTP status and the error name of Resend, because the message of a Resend error can contain an address. An error
/// response has the wait of its header <c>retry-after</c> in seconds as <see cref="Failure.RetryAfter"/>, or no wait
/// when the header is missing or is not a count of seconds (D306).
/// </summary>
public sealed class ResendEmailClient : IEmailClient
{
    private readonly IHttpClientFactory _httpClients;

    private readonly IOptions<ResendOptions> _options;

    /// <summary>Creates the client. Only the setup method of the package calls it.</summary>
    /// <param name="httpClients">The factory of the HTTP client <see cref="HttpClientName"/>.</param>
    /// <param name="options">The settings.</param>
    /// <param name="logger">The logger of the API key errors, or null for no log.</param>
    /// <param name="classifiers">
    /// The exception classifiers of the host (D141). The client asks them before its built-in mapping of an exception. An
    /// error response of Resend is not an exception, so they do not see it. Null means none.
    /// </param>
    internal ResendEmailClient(
        IHttpClientFactory httpClients,
        IOptions<ResendOptions> options,
        ILogger<ResendEmailClient>? logger = null,
        IEnumerable<IExceptionClassifier<ResendEmailClient>>? classifiers = null)
    {
        _httpClients = httpClients;
        _options = options;
        _logger = logger ?? NullLogger<ResendEmailClient>.Instance;
        _classifiers = [.. classifiers ?? []];
    }

    private readonly IExceptionClassifier<ResendEmailClient>[] _classifiers;

    /// <summary>The name of the HTTP client of the Resend API.</summary>
    public const string HttpClientName = "MsgHatch.Resend";

    /// <summary>The name of the email tag that holds the outgoing message id.</summary>
    public const string MessageIdTag = "msghatch-id";

    // Resend refuses a request with no User-Agent header (HTTP 403). It keeps an Idempotency-Key for 24 hours, and gives
    // the first response again for a repeated request, without a second email.
    private const string _idempotencyKey = "Idempotency-Key";

    private static readonly Uri _emails = new("https://api.resend.com/emails");
    private static readonly Uri _domains = new("https://api.resend.com/domains");
    private static readonly ProductInfoHeaderValue _userAgent =
        new(typeof(ResendEmailClient).Assembly.GetName().Name!, typeof(ResendEmailClient).Assembly.GetName().Version!.ToString(3));

    private readonly ILogger _logger;

    /// <inheritdoc />
    public async ValueTask<FailureOr<PublishReceipt>> SendAsync(
        Guid messageId, EmailMessage message, IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(attachments);
        try
        {
            var files = attachments.Count == 0 ? null : await AttachmentsOfAsync(attachments, ct);
            using var request = RequestOf(HttpMethod.Post, _emails);
            request.Headers.Add(_idempotencyKey, messageId.ToString());
            request.Content = JsonContent.Create(BodyOf(messageId, message, files), ResendJson.Default.ResendEmail);
            using var response = await _httpClients.CreateClient(HttpClientName).SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                return SendErrorOf(messageId, response.StatusCode, await ErrorNameOf(response, ct)) with { RetryAfter = RetryAfterOf(response) };
            }

            return new PublishReceipt(await ProviderIdOfAsync(messageId, response, ct));
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    /// <summary>
    /// Reads the domains of the account. Resend answers a key that can only send with 401 <c>restricted_api_key</c>,
    /// which proves that the key is valid and that the API answers. An error of the API key gives
    /// <see cref="FailureTypes.Unauthenticated"/> (D448).
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null when Resend accepts emails of the key, else the error.</returns>
    public async ValueTask<Failure?> CheckHealthAsync(CancellationToken ct)
    {
        try
        {
            using var request = RequestOf(HttpMethod.Get, _domains);
            using var response = await _httpClients.CreateClient(HttpClientName).SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                return null;
            }

            var name = await ErrorNameOf(response, ct);
            return IsAKeyThatCanOnlySend(response.StatusCode, name)
                ? null
                : HealthErrorOf(response.StatusCode, name) with { RetryAfter = RetryAfterOf(response) };
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    private HttpRequestMessage RequestOf(HttpMethod method, Uri uri)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.Value.ApiKey);
        request.Headers.UserAgent.Add(_userAgent);
        return request;
    }

    private ResendEmail BodyOf(Guid messageId, EmailMessage message, ResendAttachment[]? files) => new(
        message.From?.ToString() ?? _options.Value.SenderAddress, [.. message.To.Select(TextOf)], message.Subject, message.HtmlBody, message.TextBody,
        ArrayOf(message.Cc), ArrayOf(message.Bcc), ArrayOf(message.ReplyTo), [new ResendTag(MessageIdTag, messageId.ToString())], files);

    /// <summary>The attachments of the API, with the content of each stream in Base64 (D611).</summary>
    private static async Task<ResendAttachment[]> AttachmentsOfAsync(IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct)
    {
        var files = new ResendAttachment[attachments.Count];
        for (var index = 0; index < files.Length; index++)
        {
            var attachment = attachments[index];
            using var content = new MemoryStream();
            await attachment.Content.CopyToAsync(content, ct);
            files[index] = new ResendAttachment(Convert.ToBase64String(content.GetBuffer(), 0, (int)content.Length), attachment.FileName, attachment.ContentType);
        }

        return files;
    }

    private static string[]? ArrayOf(IReadOnlyList<EmailAddress>? addresses) => addresses is null ? null : [.. addresses.Select(TextOf)];

    private static string TextOf(EmailAddress address) => address.ToString();

    /// <summary>
    /// Reads the id of a sent email. Each status 2xx is a success, so a reply that has no readable id gives no id and a
    /// Warning, and never a failure. A cancel of the caller is not caught.
    /// </summary>
    private async Task<string?> ProviderIdOfAsync(Guid messageId, HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var sent = await response.Content.ReadFromJsonAsync(ResendJson.Default.ResendSentEmail, ct);
            return sent?.Id;
        }
        catch (Exception exception) when (!IsACancelOf(exception, ct))
        {
            _logger.UnreadableReplyOfASentEmail(messageId, (int)response.StatusCode, exception.GetType().Name);
            return null;
        }
    }

    private static bool IsACancelOf(Exception exception, CancellationToken ct) => exception is OperationCanceledException && ct.IsCancellationRequested;

    private static async Task<string?> ErrorNameOf(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var error = await response.Content.ReadFromJsonAsync(ResendJson.Default.ResendError, ct);
            return error?.Name;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static TimeSpan? RetryAfterOf(HttpResponseMessage response) => response.Headers.RetryAfter?.Delta;

    private static bool IsAKeyThatCanOnlySend(HttpStatusCode status, string? name) =>
        status == HttpStatusCode.Unauthorized && name == "restricted_api_key";

    private static bool IsAnErrorOfTheApiKey(HttpStatusCode status, string? name) =>
        status == HttpStatusCode.Unauthorized
        || (status == HttpStatusCode.Forbidden && name is "restricted_api_key" or "suspended_api_key");

    private Failure SendErrorOf(Guid messageId, HttpStatusCode status, string? name) => status switch
    {
        HttpStatusCode.TooManyRequests => ResendError(FailureTypes.RateLimited, status, name),
        >= HttpStatusCode.InternalServerError => ResendError(FailureTypes.Unavailable, status, name),
        _ when IsAnErrorOfTheApiKey(status, name) => ApiKeyErrorOf(status, name),
        HttpStatusCode.Forbidden => AccountRefusalOf(messageId, status, name),
        HttpStatusCode.Conflict when name == "concurrent_idempotent_requests" => ResendError(FailureTypes.Unavailable, status, name),
        _ => ResendError(FailureTypes.Rejected, status, name),
    };

    private static Failure HealthErrorOf(HttpStatusCode status, string? name) => status switch
    {
        HttpStatusCode.TooManyRequests => ResendError(FailureTypes.RateLimited, status, name),
        _ when IsAnErrorOfTheApiKey(status, name) || IsAKeyThatTheDomainsRequestRefuses(status, name) =>
            ResendError(FailureTypes.Unauthenticated, status, name),
        _ => ResendError(FailureTypes.Unavailable, status, name),
    };

    /// <summary>
    /// Resend answers <c>GET /domains</c> with 400 <c>validation_error</c> for a key that it does not know. The request
    /// has no input, so the error comes from the key (D448).
    /// </summary>
    private static bool IsAKeyThatTheDomainsRequestRefuses(HttpStatusCode status, string? name) =>
        status == HttpStatusCode.BadRequest && name == "validation_error";

    private Failure ApiKeyErrorOf(HttpStatusCode status, string? name)
    {
        _logger.ApiKeyCannotSend((int)status, name);
        return ResendError(FailureTypes.Unauthenticated, status, name);
    }

    /// <summary>
    /// A 403 that is no error of the API key refuses the setup of the account, for example a domain of <c>from</c> that is not
    /// verified, so the message stays pending until an administrator acts (D578).
    /// </summary>
    private Failure AccountRefusalOf(Guid messageId, HttpStatusCode status, string? name)
    {
        _logger.AccountRefusesTheEmail(messageId, (int)status, name);
        return ResendError(FailureTypes.Unavailable, status, name);
    }

    private static Failure ResendError(FailureType type, HttpStatusCode status, string? name) =>
        new(type, $"Resend: HTTP {(int)status} {name}".TrimEnd());

    private Failure ErrorOf(Exception exception, CancellationToken ct) => exception switch
    {
        OperationCanceledException when ct.IsCancellationRequested => new Failure(FailureTypes.OperationCancelled),
        _ when _classifiers.Classify(exception) is { } type => new Failure(type, $"Resend: {exception.GetType().Name}", exception),
        OperationCanceledException => new Failure(
            FailureTypes.Unavailable, $"Resend: the request did not end within the Timeout of {_options.Value.Timeout}.", exception),
        HttpRequestException => new Failure(FailureTypes.Unavailable, $"Resend: {nameof(HttpRequestException)}", exception),
        _ => new Failure(FailureTypes.Exception, $"Resend: {exception.GetType().Name}", exception),
    };
}
