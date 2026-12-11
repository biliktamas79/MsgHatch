using System.Collections.Frozen;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Amazon.SimpleNotificationService;
using Amazon.SimpleNotificationService.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using AmazonServiceException = Amazon.Runtime.AmazonServiceException;

namespace MsgHatch.Channels.Broker.AmazonSns;

/// <summary>
/// The Amazon SNS implementation of <see cref="IBrokerClient"/> (D300). Each publish is one <c>Publish</c> call to the
/// topic of the content type of the message: the payload JSON is the message, and each header is a <c>String</c>
/// message attribute. The message id of SNS is the provider message id of the receipt. The client converts each
/// exception of the AWS SDK into a <see cref="Failure"/>, and does not throw. An error message names only the exception
/// type, because the text of an SNS exception can contain a header value.
/// </summary>
/// <remarks>
/// The client checks the headers before the call, because SNS sends at most 10 message attributes to an SQS
/// subscription with raw message delivery, and discards a message with more attributes there with no error to the
/// sender (D301). A header name or value that SNS does not accept gives <see cref="FailureTypes.ValidationFailed"/> too.
/// A missing topic, a missing permission, and an error of the KMS key give <see cref="FailureTypes.Unavailable"/> and a
/// Critical log, so the messages stay pending until an administrator acts (D302). So does each other AWS error with the
/// status 401 or 403 (D447). Credentials that AWS refused give
/// <see cref="FailureTypes.Unauthenticated"/> and a Critical log of their own (D446, D450), and a credential source of the
/// AWS SDK that gives no credentials gives <see cref="FailureTypes.CredentialsUnavailable"/> and a Critical log (D449). A throttle of <c>Publish</c> comes
/// from the SDK as the base exception with the code <c>Throttled</c>, so the client also reads the throttle codes and
/// the status 429. An error has the wait of the header <c>x-amz-retry-after</c> in milliseconds, or else of the header
/// <c>Retry-After</c> in seconds, as <see cref="Failure.RetryAfter"/>, or no wait when the response has neither (D306).
/// </remarks>
public sealed partial class AmazonSnsBrokerClient : IBrokerClient
{
    private readonly IAmazonSimpleNotificationService _sns;

    private readonly IOptions<AmazonSnsOptions> _options;

    /// <summary>Creates the client. Only the setup method of the package calls it.</summary>
    /// <param name="sns">The SNS client of the AWS SDK.</param>
    /// <param name="options">The settings.</param>
    /// <param name="logger">The logger of the errors that need an administrator, or null for no log.</param>
    /// <param name="classifiers">
    /// The exception classifiers of the host (D141). The client asks them before its built-in mapping. Null means none.
    /// </param>
    internal AmazonSnsBrokerClient(
        IAmazonSimpleNotificationService sns,
        IOptions<AmazonSnsOptions> options,
        ILogger<AmazonSnsBrokerClient>? logger = null,
        IEnumerable<IExceptionClassifier<AmazonSnsBrokerClient>>? classifiers = null)
    {
        _sns = sns;
        _options = options;
        _logger = logger ?? NullLogger<AmazonSnsBrokerClient>.Instance;
        _classifiers = [.. classifiers ?? []];
    }

    /// <summary>The most headers of one message (D301).</summary>
    public const int MaxHeaders = 10;

    private const string _string = "String";

    private readonly ILogger _logger;

    private readonly IExceptionClassifier<AmazonSnsBrokerClient>[] _classifiers;

    private FrozenDictionary<string, string>? _topicsOfTheContentTypes;

    /// <inheritdoc />
    public async ValueTask<FailureOr<PublishReceipt>> PublishAsync(BrokerPublish publish, CancellationToken ct)
    {
        if (TopicOf(publish.ContentType) is not { } topic)
        {
            return new Failure(
                FailureTypes.NotFound,
                $"Amazon SNS: Topics of AmazonSnsOptions has no topic for the content type {publish.ContentType}, and DefaultTopicArn has no value. Set a topic for the registration in Topics, or DefaultTopicArn.");
        }

        if (HeaderFailureOf(publish.Headers) is { } failure)
        {
            return new Failure(FailureTypes.ValidationFailed, $"Amazon SNS: {failure}");
        }

        try
        {
            var response = await _sns.PublishAsync(RequestOf(topic, publish), ct);
            return new PublishReceipt(response.MessageId);
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    /// <summary>
    /// Reads the attributes of each configured topic, the default topic and the topic of each registration, one time for
    /// each topic. So the channel check finds a missing topic or a missing permission (D283, D302).
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null when SNS gives the attributes of each topic, else the error of the first topic that fails.</returns>
    public async ValueTask<Failure?> CheckHealthAsync(CancellationToken ct)
    {
        foreach (var topic in ConfiguredTopicsOf(_options.Value))
        {
            try
            {
                await _sns.GetTopicAttributesAsync(new GetTopicAttributesRequest { TopicArn = topic }, ct);
            }
            catch (Exception exception)
            {
                return ErrorOf(exception, ct);
            }
        }

        return null;
    }

    private static IEnumerable<string> ConfiguredTopicsOf(AmazonSnsOptions options) =>
        new[] { options.DefaultTopicArn }.Concat(options.Topics.Values).OfType<string>().Distinct(StringComparer.Ordinal);

    private string? TopicOf(string contentType) =>
        (_topicsOfTheContentTypes ??= TopicsOfTheContentTypes(_options.Value)).TryGetValue(contentType, out var topic)
            ? topic
            : _options.Value.DefaultTopicArn;

    private static FrozenDictionary<string, string> TopicsOfTheContentTypes(AmazonSnsOptions options) =>
        options.Topics.ToFrozenDictionary(
            static topic => $"{BrokerChannel.Id.Name}:{topic.Key}", static topic => topic.Value, StringComparer.Ordinal);

    private static string? HeaderFailureOf(IReadOnlyDictionary<string, string> headers)
    {
        if (headers.Count > MaxHeaders)
        {
            return $"a message must have at most {MaxHeaders} headers, because SNS sends at most {MaxHeaders} message attributes to an SQS subscription with raw message delivery (D301). It has {headers.Count}.";
        }

        foreach (var (name, value) in headers)
        {
            if (!AttributeName().IsMatch(name))
            {
                return $"the header name {name} must be a message attribute name of SNS: 1 to 256 ASCII letters, digits, _, -, and ., with no . at its start or end, no .., and no prefix aws. or amazon.";
            }

            if (!IsAttributeValue(value))
            {
                return $"the value of the header {name} must not be empty, and must have no surrogate character, because SNS does not accept it as a message attribute value.";
            }
        }

        return null;
    }

    private static bool IsAttributeValue(string? value) =>
        !string.IsNullOrEmpty(value) && value.AsSpan().IndexOfAnyInRange('\uD800', '\uDFFF') < 0;

    private static PublishRequest RequestOf(string topic, BrokerPublish publish) => new()
    {
        TopicArn = topic,
        Message = JsonSerializer.Serialize(publish.Payload, publish.PayloadJson),
        MessageAttributes = publish.Headers.ToDictionary(
            static header => header.Key, static header => new MessageAttributeValue { DataType = _string, StringValue = header.Value },
            StringComparer.Ordinal),
    };

    private Failure ErrorOf(Exception exception, CancellationToken ct) => exception switch
    {
        OperationCanceledException when ct.IsCancellationRequested => new Failure(FailureTypes.OperationCancelled),
        _ when _classifiers.Classify(exception) is { } type => SnsError(type, exception),
        ThrottledException or KMSThrottlingException or AmazonServiceException { ErrorCode: "Throttled" or "Throttling" or "KMSThrottling" }
            or AmazonServiceException { StatusCode: HttpStatusCode.TooManyRequests } => SnsError(FailureTypes.RateLimited, exception),
        AmazonServiceException refused when refused is InvalidSecurityException || AwsCredentialFailures.IsRefused(refused) =>
            RefusedCredentialsErrorOf(refused),
        _ when AwsCredentialFailures.IsSourceFailure(exception) => CredentialSourceErrorOf(exception),
        NotFoundException or AuthorizationErrorException or KMSAccessDeniedException or KMSDisabledException or KMSInvalidStateException
            or KMSNotFoundException or KMSOptInRequiredException
            or AmazonServiceException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } => AdministratorErrorOf(exception),
        InvalidParameterException or InvalidParameterValueException or JsonException or NotSupportedException => SnsError(FailureTypes.Rejected, exception),
        HttpRequestException or InternalErrorException or AmazonServiceException { StatusCode: >= HttpStatusCode.InternalServerError } =>
            SnsError(FailureTypes.Unavailable, exception),
        _ => SnsError(FailureTypes.Exception, exception),
    };

    /// <summary>
    /// The error of credentials that AWS refused (D446). The reason of the log record is the error code of AWS, for
    /// example <c>InvalidClientTokenId</c>, or else the name of the exception type (D450).
    /// </summary>
    private Failure RefusedCredentialsErrorOf(AmazonServiceException exception)
    {
        _logger.CredentialsRefused(exception.ErrorCode is { Length: > 0 } code ? code : exception.GetType().Name);
        return SnsError(FailureTypes.Unauthenticated, exception);
    }

    /// <summary>
    /// The error of a credential source of the AWS SDK that gave no credentials (D449). The reason of the log record is the
    /// name of the exception type, because the text of the exception names profiles and files of the machine (D450).
    /// </summary>
    private Failure CredentialSourceErrorOf(Exception exception)
    {
        var reason = exception.GetType().Name;
        _logger.CredentialsUnavailable(reason);
        return SnsError(FailureTypes.CredentialsUnavailable, exception);
    }

    /// <summary>
    /// The error of a topic, a permission, or a KMS key that an administrator must fix (D302, D447). The reason of the log
    /// record is the name of the exception type, or the AWS error code of the base exception of SNS, whose name tells
    /// nothing, for example <c>AccessDenied</c>.
    /// </summary>
    private Failure AdministratorErrorOf(Exception exception)
    {
        var reason = ReasonOf(exception);
        _logger.TopicCannotReceive(reason);
        return SnsError(FailureTypes.Unavailable, exception);
    }

    private static string ReasonOf(Exception exception) =>
        exception.GetType() == typeof(AmazonSimpleNotificationServiceException)
        && exception is AmazonServiceException { ErrorCode: { Length: > 0 } code }
            ? code
            : exception.GetType().Name;

    private static Failure SnsError(FailureType type, Exception exception) =>
        new(type, $"Amazon SNS: {exception.GetType().Name}", exception) { RetryAfter = AwsRetryAfter.Of(exception) };

    [GeneratedRegex(@"^(?!(?i:aws|amazon)\.)(?!\.)(?!.*\.\.)[A-Za-z0-9_.-]{1,256}(?<!\.)$")]
    private static partial Regex AttributeName();
}
