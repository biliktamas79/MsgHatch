using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.Resend.Tests.Unit.TestTypes;
using MsgHatch.Channels.Email.Tests.Unit.Contracts;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using ResendConflictClassifier = MsgHatch.Tests.Unit.TestTypes.ConflictClassifier<MsgHatch.Channels.Email.Resend.ResendEmailClient>;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestAddresses;

namespace MsgHatch.Channels.Email.Resend.Tests.Unit;

/// <summary>
/// The Resend client: the use cases of the email client contract, and the rules that only Resend has: the request, the
/// sender address, the error of each Resend response, and the health check of the API key.
/// </summary>
public sealed class ResendEmailClientUnitTests : EmailClientTestsBase<IEmailClient>
{
    private const string _address = "client1@example.com";
    private const string _apiKey = "re_test_123";

    private static readonly string _rateLimitBody = FakeResendApi.ErrorBody(429, "rate_limit_exceeded", "Too many requests.");

    private readonly FakeResendApi _api;
    private readonly FakeLogger<ResendEmailClient> _logger;

    public ResendEmailClientUnitTests()
        : this(new ResendTestDriver(), new FakeLogger<ResendEmailClient>())
    {
    }

    private ResendEmailClientUnitTests(ResendTestDriver driver, FakeLogger<ResendEmailClient> logger)
        : base(ResendHost.ClientOf(driver.Api.Clients(), AnOptions(), logger), driver)
    {
        _api = driver.Api;
        _logger = logger;
    }

    public static TheoryData<string, int, string, int> ErrorResponseRows => new()
    {
        { "a validation error", 400, FakeResendApi.ErrorBody(400, "validation_error", "The `to` field is invalid."), 403 },
        { "a missing field", 422, FakeResendApi.ErrorBody(422, "missing_required_field", "The `to` field is missing."), 403 },
        { "a recipient that the resend.dev sender cannot reach", 403, FakeResendApi.ErrorBody(403, "validation_error", $"You can only send testing emails to your own email address ({_address})."), 503 },
        { "a changed body under the same idempotency key", 409, FakeResendApi.ErrorBody(409, "invalid_idempotent_request", "The body does not match."), 403 },
        { "a send in progress under the same idempotency key", 409, FakeResendApi.ErrorBody(409, "concurrent_idempotent_requests", "Another request is in progress."), 503 },
        { "a missing API key", 401, FakeResendApi.ErrorBody(401, "missing_api_key", "Missing API key."), 401 },
        { "an invalid API key", 401, FakeResendApi.ErrorBody(401, "validation_error", "API key is invalid"), 401 },
        { "an inactive API key", 403, FakeResendApi.ErrorBody(403, "restricted_api_key", "API key is not active"), 401 },
        { "a suspended API key", 403, FakeResendApi.ErrorBody(403, "suspended_api_key", "This API key is suspended"), 401 },
        { "the rate limit", 429, FakeResendApi.ErrorBody(429, "rate_limit_exceeded", "Too many requests."), 429 },
        { "the daily quota", 429, FakeResendApi.ErrorBody(429, "daily_quota_exceeded", "You have exceeded your daily email sending quota."), 429 },
        { "an HTTP 499 response with no body", 499, "", 403 },
        { "an HTTP 500 response", 500, FakeResendApi.ErrorBody(500, "application_error", "An unexpected error occurred."), 503 },
        { "an HTTP 502 response with an HTML body", 502, "<html>Bad gateway</html>", 503 },
        { "an HTTP 503 response", 503, FakeResendApi.ErrorBody(503, "service_unavailable", "API is temporarily unavailable"), 503 },
    };

    public static TheoryData<string, Exception, int> ExceptionRows => new()
    {
        { "no network", new HttpRequestException("No connection."), 503 },
        { "a timeout of the HTTP client", new TaskCanceledException("The request timed out."), 503 },
        { "another exception", new InvalidOperationException("Defect."), 500 },
    };

    public static TheoryData<string, string?, int?> RetryAfterRows => new()
    {
        { "retry-after in seconds", "3", 3 },
        { "no header: no wait", null, null },
        { "a date: no wait", "Wed, 21 Oct 2026 07:28:00 GMT", null },
        { "a negative count: no wait", "-3", null },
        { "not a count: no wait", "soon", null },
    };

    public static TheoryData<string, int, string, string?> ApiKeyErrorRows => new()
    {
        { "a missing API key", 401, FakeResendApi.ErrorBody(401, "missing_api_key", $"Missing API key for {_address}."), "missing_api_key" },
        { "a suspended API key", 403, FakeResendApi.ErrorBody(403, "suspended_api_key", $"The API key of {_address} is suspended."), "suspended_api_key" },
        { "a refused API key with no error name", 401, "{}", null },
    };

    public static TheoryData<string, int, string, int> HealthErrorRows => new()
    {
        { "the rate limit", 429, FakeResendApi.ErrorBody(429, "rate_limit_exceeded", "Too many requests."), 429 },
        { "an invalid API key", 400, FakeResendApi.ErrorBody(400, "validation_error", "API key is invalid"), 401 },
        { "a missing API key", 401, FakeResendApi.ErrorBody(401, "missing_api_key", "Missing API key."), 401 },
        { "an inactive API key", 403, FakeResendApi.ErrorBody(403, "restricted_api_key", "API key is not active"), 401 },
        { "a suspended API key", 403, FakeResendApi.ErrorBody(403, "suspended_api_key", "This API key is suspended"), 401 },
        { "an HTTP 500 response", 500, FakeResendApi.ErrorBody(500, "application_error", "An unexpected error occurred."), 503 },
    };

    public static TheoryData<string, string, string?, string> SenderAddressRows => new()
    {
        { "no sender name", "noreply@example.com", null, "noreply@example.com" },
        { "an empty sender name", "noreply@example.com", "", "noreply@example.com" },
        { "a sender name of only whitespace", "noreply@example.com", "   ", "noreply@example.com" },
        { "a sender name", "noreply@example.com", "Example", "Example <noreply@example.com>" },
        { "a sender name with accented letters", "noreply@example.com", "Példa Kft.", "Példa Kft. <noreply@example.com>" },
        { "G-5: a sender name with a comma", "noreply@example.com", "Smith, John", "\"Smith, John\" <noreply@example.com>" },
        { "G-5: a sender name with each special character", "noreply@example.com", "a;b<c>d(e)f[g]h:i", "\"a;b<c>d(e)f[g]h:i\" <noreply@example.com>" },
        { "G-5: a sender name with a quote and a backslash", "noreply@example.com", "The \"Best\\\" Shop", "\"The \\\"Best\\\\\\\" Shop\" <noreply@example.com>" },
        { "G-5: a sender name with a dot and no special character", "noreply@example.com", "Example Kft.", "Example Kft. <noreply@example.com>" },
        { "G-5: a sender name with accented letters and a comma", "noreply@example.com", "Példa, Kft.", "\"Példa, Kft.\" <noreply@example.com>" },
        { "an address with < and >", "Example <noreply@example.com>", "Other", "Example <noreply@example.com>" },
    };

    [Fact]
    public async Task SendAsync_Email_PostsOneRequestWithTheJsonOfTheEmail()
    {
        // Arrange
        var id = Guid.NewGuid();
        string[] cc = ["cc1@example.com", "cc2@example.com"];
        string[] bcc = ["bcc1@example.com", "bcc2@example.com"];
        string[] to = ["client1@example.com", "Ödön Űr <odon@example.com>"];
        string[] replyTo = ["support@example.com", "Help <help@example.com>"];
        var email = TestMessages.AnEmail(
            to: [.. to.Select(An)], subject: "Ödön Űr rendelése", cc: [.. cc.Select(An)], bcc: [.. bcc.Select(An)], replyTo: [.. replyTo.Select(An)]);
        var expected = new JsonObject
        {
            ["from"] = "Example <noreply@example.com>",
            ["to"] = JsonArrayOf(to),
            ["subject"] = email.Subject,
            ["html"] = email.HtmlBody,
            ["text"] = email.TextBody,
            ["cc"] = JsonArrayOf(cc),
            ["bcc"] = JsonArrayOf(bcc),
            ["reply_to"] = JsonArrayOf(replyTo),
            ["tags"] = new JsonArray(new JsonObject { ["name"] = "msghatch-id", ["value"] = id.ToString() }),
        };

        // Act
        await Client.SendAsync(id, email, [], Ct);

        // Assert
        var request = Assert.Single(_api.Requests);
        Assert.Equal(
            (HttpMethod.Post, "https://api.resend.com/emails", expected.ToJsonString()),
            (request.Method, request.Uri?.ToString(), request.Json?.ToJsonString()));
    }

    [Fact]
    public async Task SendAsync_EmailWithNoHtmlBodyAndNoCopies_SendsNoFieldForThem()
    {
        // Arrange
        var id = Guid.NewGuid();
        var email = TestMessages.AnEmail() with { HtmlBody = null };
        var expected = new JsonObject
        {
            ["from"] = "Example <noreply@example.com>",
            ["to"] = JsonArrayOf(email.To.Select(static address => address.ToString())),
            ["subject"] = email.Subject,
            ["text"] = email.TextBody,
            ["tags"] = new JsonArray(new JsonObject { ["name"] = "msghatch-id", ["value"] = id.ToString() }),
        };

        // Act
        await Client.SendAsync(id, email, [], Ct);

        // Assert
        Assert.Equal(expected.ToJsonString(), Assert.Single(_api.Requests).Json?.ToJsonString());
    }

    [Fact]
    public async Task SendAsync_OutgoingMessageId_SendsItAsTheIdempotencyKey()
    {
        // Arrange
        var id = Guid.NewGuid();

        // Act
        await Client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(id.ToString(), Assert.Single(_api.Requests).Header("Idempotency-Key"));
    }

    [Fact]
    public async Task SendAsync_Email_SendsTheApiKeyAsABearerTokenAndAUserAgent()
    {
        // Act
        await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        var request = Assert.Single(_api.Requests);
        Assert.Equal(($"Bearer {_apiKey}", false), (request.Header("Authorization"), string.IsNullOrWhiteSpace(request.Header("User-Agent"))));
    }

    [Theory]
    [MemberData(nameof(SenderAddressRows))]
    public async Task SendAsync_SenderOfTheOptions_SendsFromTheSenderAddress(string row, string senderEmail, string? senderName, string expected)
    {
        // Arrange
        await using var services = ResendHost.Build(_api.Clients(), AnOptions(senderEmail, senderName));
        var client = services.GetRequiredService<IEmailClient>();

        // Act
        await client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((row, expected), (row, Assert.Single(_api.Requests).Json?["from"]?.GetValue<string>()));
    }

    [Fact]
    public async Task SendAsync_EmailWithASenderAddress_SendsFromTheAddressOfTheEmail()
    {
        // Arrange
        var email = TestMessages.AnEmail() with { From = An("Sales <sales@example.com>") };

        // Act
        await Client.SendAsync(Guid.NewGuid(), email, [], Ct);

        // Assert
        Assert.Equal(email.From?.ToString(), Assert.Single(_api.Requests).Json?["from"]?.GetValue<string>());
    }

    [Theory]
    [MemberData(nameof(ErrorResponseRows))]
    public async Task SendAsync_ErrorResponse_ReturnsTheErrorTypeOfTheResponse(string row, int status, string body, int expectedCode)
    {
        // Arrange
        _api.RespondsWith((HttpStatusCode)status, body);

        // Act
        var result = await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((row, (int?)expectedCode), (row, result.Failure?.Type.Code));
    }

    [Theory]
    [MemberData(nameof(ExceptionRows))]
    public async Task SendAsync_Exception_ReturnsTheErrorTypeOfTheException(string row, Exception exception, int expectedCode)
    {
        // Arrange
        _api.Throws(exception);

        // Act
        var result = await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((row, (int?)expectedCode), (row, result.Failure?.Type.Code));
    }

    [Fact]
    public async Task SendAsync_ClassifierKnowsTheException_ReturnsItsErrorTypeBeforeTheBuiltInMapping()
    {
        // Arrange
        await using var services = ResendHost.Build(_api.Clients(), AnOptions(), null, new ResendConflictClassifier());
        var client = services.GetRequiredService<IEmailClient>();
        _api.Throws(new HttpRequestException());

        // Act
        var result = await client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Conflict, result.Failure?.Type);
    }

    [Fact]
    public async Task SendAsync_CancelledTokenAndAClassifier_ReturnsOperationCancelled()
    {
        // Arrange
        await using var services = ResendHost.Build(_api.Clients(), AnOptions(), null, new ResendConflictClassifier());
        var client = services.GetRequiredService<IEmailClient>();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await stop.CancelAsync();
        _api.Throws(new OperationCanceledException());

        // Act
        var result = await client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], stop.Token);

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled, result.Failure?.Type);
    }

    [Theory]
    [MemberData(nameof(ApiKeyErrorRows))]
    public async Task SendAsync_ErrorOfTheApiKey_LogsACriticalRecordWithTheStatusAndTheNameAndNoAddress(string row, int status, string body, string? name)
    {
        // Arrange
        _api.RespondsWith((HttpStatusCode)status, body);

        // Act
        await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal(
            (row, LogLevel.Critical, 3000, false, status.ToString(CultureInfo.InvariantCulture), name),
            (row, record.Level, record.Id.Id, record.Message.Contains(_address, StringComparison.Ordinal), record.GetStructuredStateValue("Status"),
                record.GetStructuredStateValue("Reason")));
    }

    [Fact]
    public async Task SendAsync_Status403ValidationError_GivesUnavailableAndTheCriticalEvent3002_D578()
    {
        // Arrange
        var id = Guid.NewGuid();
        _api.RespondsWith(HttpStatusCode.Forbidden, FakeResendApi.ErrorBody(403, "validation_error", $"The domain of {_address} is not verified."));

        // Act
        var result = await Client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal(
            (FailureTypes.Unavailable, LogLevel.Critical, 3002, id.ToString(), "403", "validation_error", false),
            (result.Failure?.Type, record.Level, record.Id.Id, record.GetStructuredStateValue("OutgoingMessageId"), record.GetStructuredStateValue("Status"),
                record.GetStructuredStateValue("Reason"), record.Message.Contains(_address, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task SendAsync_Status422_GivesRejectedAndLogsNothing_D578()
    {
        // Arrange
        _api.RespondsWith(HttpStatusCode.UnprocessableEntity, FakeResendApi.ErrorBody(422, "missing_required_field", "The `to` field is missing."));

        // Act
        var result = await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((FailureTypes.Rejected, 0), (result.Failure?.Type, _logger.Collector.GetSnapshot().Count));
    }

    [Fact]
    public async Task SendAsync_RejectedEmail_LogsNothing()
    {
        // Arrange
        Driver.Fails(FailureTypes.Rejected);

        // Act
        await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Empty(_logger.Collector.GetSnapshot());
    }

    [Fact]
    public async Task SendAsync_ErrorResponseWithAnAddress_ReturnsAnErrorMessageWithNoAddress()
    {
        // Arrange
        _api.RespondsWith(HttpStatusCode.Forbidden, FakeResendApi.ErrorBody(403, "validation_error", $"You can only send testing emails to your own email address ({_address})."));

        // Act
        var result = await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.DoesNotContain(_address, result.Failure?.Message ?? _address, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckHealthAsync_Request_GetsTheDomainsWithTheApiKey()
    {
        // Arrange
        Driver.CanSend();

        // Act
        await Client.CheckHealthAsync(Ct);

        // Assert
        var request = Assert.Single(_api.Requests);
        Assert.Equal(
            (HttpMethod.Get, "https://api.resend.com/domains", $"Bearer {_apiKey}", false),
            (request.Method, request.Uri?.ToString(), request.Header("Authorization"), string.IsNullOrWhiteSpace(request.Header("User-Agent"))));
    }

    [Fact]
    public async Task CheckHealthAsync_ApiKeyThatCanOnlySend_ReturnsNull()
    {
        // Arrange
        _api.RespondsWith(HttpStatusCode.Unauthorized, FakeResendApi.ErrorBody(401, "restricted_api_key", "This API key is restricted to only send emails."));

        // Act
        var error = await Client.CheckHealthAsync(Ct);

        // Assert
        Assert.Null(error);
    }

    [Theory]
    [MemberData(nameof(HealthErrorRows))]
    public async Task CheckHealthAsync_ErrorResponse_ReturnsTheErrorTypeOfTheResponse(string row, int status, string body, int expectedCode)
    {
        // Arrange
        _api.RespondsWith((HttpStatusCode)status, body);

        // Act
        var error = await Client.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal((row, (int?)expectedCode), (row, error?.Type.Code));
    }

    [Fact]
    public async Task CheckHealthAsync_NoNetwork_ReturnsUnavailable()
    {
        // Arrange
        _api.Throws(new HttpRequestException("No connection."));

        // Act
        var error = await Client.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Theory]
    [MemberData(nameof(RetryAfterRows))]
    public async Task SendAsync_RateLimitWithAWaitHeader_ReturnsRateLimitedWithTheWaitOfTheRow(string row, string? header, int? expectedSeconds)
    {
        // Arrange
        _api.RespondsWith(HttpStatusCode.TooManyRequests, _rateLimitBody, header is null ? null : new Dictionary<string, string> { ["retry-after"] = header });

        // Act
        var result = await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(
            (row, FailureTypes.RateLimited, expectedSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null),
            (row, result.Failure?.Type, result.Failure?.RetryAfter));
    }

    [Fact]
    public async Task CheckHealthAsync_RateLimitWithAWaitHeader_ReturnsRateLimitedWithTheWait()
    {
        // Arrange
        _api.RespondsWith(HttpStatusCode.TooManyRequests, _rateLimitBody, new Dictionary<string, string> { ["retry-after"] = "3" });

        // Act
        var error = await Client.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal((FailureTypes.RateLimited, (TimeSpan?)TimeSpan.FromSeconds(3)), (error?.Type, error?.RetryAfter));
    }

    [Fact]
    public async Task SendAsync_TimeoutOfTheHttpClient_GivesUnavailable()
    {
        // Arrange
        _api.Throws(new TaskCanceledException("The request timed out.", new TimeoutException()));

        // Act
        var result = await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
    }

    [Fact]
    public async Task SendAsync_CancelOfTheCaller_GivesOperationCancelled()
    {
        // Arrange
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await stop.CancelAsync();
        _api.Throws(new TaskCanceledException("Cancelled.", null, stop.Token));

        // Act
        var result = await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], stop.Token);

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled, result.Failure?.Type);
    }

    [Fact]
    public async Task SendAsync_Status200WithABodyThatDoesNotParse_GivesASuccessWithNoProviderIdAndLogs3001()
    {
        // Arrange
        _api.RespondsWith(HttpStatusCode.OK, "<html>Not the reply of Resend.</html>");
        var id = Guid.NewGuid();

        // Act
        var result = await Client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        var record = Assert.Single(_logger.Collector.GetSnapshot(), static record => record.Id.Id == 3001);
        Assert.Equal(
            (true, (string?)null, LogLevel.Warning, id.ToString(), "200", nameof(System.Text.Json.JsonException)),
            (result.IsSuccess, result.Value.ProviderMessageId, record.Level, record.GetStructuredStateValue("OutgoingMessageId"),
                record.GetStructuredStateValue("Status"), record.GetStructuredStateValue("ExceptionType")));
    }

    [Fact]
    public async Task SendAsync_Status202WithNoBody_GivesASuccessWithNoProviderId()
    {
        // Arrange
        _api.RespondsWith(HttpStatusCode.Accepted, "");

        // Act
        var result = await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((true, (string?)null), (result.IsSuccess, result.Value.ProviderMessageId));
    }

    private static ResendOptions AnOptions(string senderEmail = "noreply@example.com", string? senderName = "Example") =>
        new() { ApiKey = _apiKey, SenderEmail = senderEmail, SenderName = senderName };

    private static JsonArray JsonArrayOf(IEnumerable<string> addresses) => new([.. addresses.Select(static address => JsonValue.Create(address))]);

    [Fact]
    public async Task SendAsync_EmailWithAnAttachment_SendsItsContentInBase64WithItsFileNameAndContentType_D611()
    {
        // Arrange
        EmailAttachmentContent[] files = [new("terms.pdf", "application/pdf", new MemoryStream("terms"u8.ToArray()))];

        // Act
        await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), files, Ct);

        // Assert
        Assert.Equal(
            """[{"content":"dGVybXM=","filename":"terms.pdf","content_type":"application/pdf"}]""",
            Assert.Single(_api.Requests).Json?["attachments"]?.ToJsonString());
    }
}
