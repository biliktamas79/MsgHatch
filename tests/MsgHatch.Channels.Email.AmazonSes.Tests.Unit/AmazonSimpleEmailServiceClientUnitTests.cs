using System.Text;
using System.Net;
using Amazon.Runtime;
using Amazon.Runtime.CredentialManagement;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.AmazonSes.Tests.Unit.TestTypes;
using MsgHatch.Channels.Email.Tests.Unit.Contracts;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using AwsErrorType = Amazon.Runtime.ErrorType;
using SesConflictClassifier = MsgHatch.Tests.Unit.TestTypes.ConflictClassifier<MsgHatch.Channels.Email.AmazonSes.AmazonSimpleEmailServiceClient>;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestAddresses;

namespace MsgHatch.Channels.Email.AmazonSes.Tests.Unit;

/// <summary>
/// The Amazon SES client: the use cases of the email client contract, and the rules that only SES has: the request, the
/// sender address, the error of each SES exception, and the health check of the account (section 4.4, phase 4).
/// </summary>
public sealed class AmazonSimpleEmailServiceClientUnitTests : EmailClientTestsBase<IEmailClient>
{
    private const string _address = "client1@example.com";

    private readonly IAmazonSimpleEmailServiceV2 _ses;
    private readonly FakeLogger<AmazonSimpleEmailServiceClient> _logger;

    public AmazonSimpleEmailServiceClientUnitTests()
        : this(new SesTestDriver(), new FakeLogger<AmazonSimpleEmailServiceClient>())
    {
    }

    private AmazonSimpleEmailServiceClientUnitTests(SesTestDriver driver, FakeLogger<AmazonSimpleEmailServiceClient> logger)
        : base(SesHost.ClientOf(driver.Ses, AnOptions(), logger), driver)
    {
        _ses = driver.Ses;
        _logger = logger;
    }

    public static TheoryData<string, Exception, int> ExceptionRows => new()
    {
        { "too many requests", new TooManyRequestsException("Too many requests."), 429 },
        { "a limit", new LimitExceededException("Limit exceeded."), 429 },
        { "sending paused", new SendingPausedException("Sending is paused."), 503 },
        { "account suspended", new AccountSuspendedException("The account is suspended."), 503 },
        { "no network", new HttpRequestException("No connection."), 503 },
        { "an HTTP 499 response", AnHttpError(499), 500 },
        { "an HTTP 500 response", AnHttpError(500), 503 },
        { "an HTTP 501 response", AnHttpError(501), 503 },
        { "an HTTP 403 response", AnHttpError(403), 503 },
        { "D447: an action that the account may not do, with the status 401", AnAuthorizationError("NotAuthorized", 401), 503 },
        { "a rejected message", new MessageRejectedException("Rejected."), 403 },
        { "a bad request", new BadRequestException("Bad request."), 403 },
        { "an unknown identity", new NotFoundException("Not found."), 403 },
        { "another exception", new InvalidOperationException("Defect."), 500 },
        { "D446: an access key that AWS does not know", ARefusedCredential("UnrecognizedClientException"), 401 },
        { "D446: an access key that AWS does not know, of the query protocol", ARefusedCredential("InvalidClientTokenId"), 401 },
        { "D446: a wrong signature", ARefusedCredential("SignatureDoesNotMatch"), 401 },
        { "D446: a wrong signature, of the JSON protocol", ARefusedCredential("InvalidSignatureException"), 401 },
        { "D446: an incomplete signature", ARefusedCredential("IncompleteSignature"), 401 },
        { "D446: no access key", ARefusedCredential("MissingAuthenticationToken"), 401 },
        { "D446: no access key, of the JSON protocol", ARefusedCredential("MissingAuthenticationTokenException"), 401 },
        { "D446: an expired token", ARefusedCredential("ExpiredToken"), 401 },
        { "D446: an expired token, of the JSON protocol", ARefusedCredential("ExpiredTokenException"), 401 },
        { "D449: no credentials in the default credential chain", new AmazonClientException("Failed to resolve AWS credentials."), 424 },
        { "D449: a profile that does not exist", new ProfileNotFoundException("The profile does not exist."), 424 },
        { "D449: a credential process that failed", new ProcessAWSCredentialException("The process failed."), 424 },
        { "D449: a federated sign-in that failed", new FederatedAuthenticationFailureException("The sign-in failed."), 424 },
        { "D449: a federated sign-in that the user cancelled", new FederatedAuthenticationCancelledException("The user cancelled."), 424 },
    };

    public static TheoryData<string> RefusedCredentialCodeRows =>
    [
        "UnrecognizedClientException", "InvalidClientTokenId", "SignatureDoesNotMatch", "InvalidSignatureException", "IncompleteSignature",
        "MissingAuthenticationToken", "MissingAuthenticationTokenException", "ExpiredToken", "ExpiredTokenException",
    ];

    public static TheoryData<string, string?, string?, double?> WaitHeaderRows => new()
    {
        { "x-amz-retry-after in milliseconds", "2500", null, 2.5 },
        { "Retry-After in seconds", null, "3", 3 },
        { "both headers: x-amz-retry-after", "2500", "3", 2.5 },
        { "no header: no wait", null, null, null },
        { "headers that are not a count: no wait", "soon", "Wed, 21 Oct 2026 07:28:00 GMT", null },
        { "a negative count: no wait", "-5", "-3", null },
    };

    public static TheoryData<string, Exception> AccountErrorRows => new()
    {
        { "sending paused", new SendingPausedException($"Sending is paused for {_address}.") },
        { "account suspended", new AccountSuspendedException($"The account of {_address} is suspended.") },
        { "no permission", AnAccessDenied() },
        { "D447: an action that the account may not do, with the status 401", AnAuthorizationError("NotAuthorized", 401) },
    };

    public static TheoryData<string, string, string?, string> SenderAddressRows => new()
    {
        { "no sender name", "noreply@example.com", null, "noreply@example.com" },
        { "an empty sender name", "noreply@example.com", "", "noreply@example.com" },
        { "a sender name of only whitespace", "noreply@example.com", "   ", "noreply@example.com" },
        { "a sender name", "noreply@example.com", "Example", "Example <noreply@example.com>" },
        { "G-5: a sender name with a comma", "noreply@example.com", "Smith, John", "\"Smith, John\" <noreply@example.com>" },
        { "G-5: a sender name with each special character", "noreply@example.com", "a;b<c>d(e)f[g]h:i", "\"a;b<c>d(e)f[g]h:i\" <noreply@example.com>" },
        { "G-5: a sender name with a quote and a backslash", "noreply@example.com", "The \"Best\\\" Shop", "\"The \\\"Best\\\\\\\" Shop\" <noreply@example.com>" },
        { "G-5: a sender name with a dot and no special character", "noreply@example.com", "Example Kft.", "Example Kft. <noreply@example.com>" },
        { "a sender name with accented letters", "noreply@example.com", "Példa Kft.", "=?UTF-8?B?UMOpbGRhIEtmdC4=?= <noreply@example.com>" },
        {
            "a name of 44 bytes in one word", "noreply@example.com", "é" + new string('a', 42),
            "=?UTF-8?B?w6lhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWE=?= <noreply@example.com>"
        },
        {
            "a name of 45 bytes in one word", "noreply@example.com", "é" + new string('a', 43),
            "=?UTF-8?B?w6lhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFh?= <noreply@example.com>"
        },
        {
            "a name of 46 bytes in two words", "noreply@example.com", "é" + new string('a', 44),
            "=?UTF-8?B?w6lhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFh?= =?UTF-8?B?YQ==?= <noreply@example.com>"
        },
        {
            "a letter of two bytes after 44 bytes in the next word", "noreply@example.com", new string('a', 44) + "é",
            "=?UTF-8?B?YWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWFhYWE=?= =?UTF-8?B?w6k=?= <noreply@example.com>"
        },
        { "an address with < and >", "Example <noreply@example.com>", "Other", "Example <noreply@example.com>" },
    };

    public static TheoryData<string, string, string> AddressFormRows => new()
    {
        { "an address only", "client1@example.com", "client1@example.com" },
        { "an ASCII name with a comma", "\"Smith, John\" <john@example.com>", "\"Smith, John\" <john@example.com>" },
        { "a name with accents", "Ödön Űr <odon@example.com>", "=?UTF-8?B?w5Zkw7ZuIMWwcg==?= <odon@example.com>" },
        { "a domain with accents", "odon@példa.hu", "odon@xn--plda-bpa.hu" },
        { "a name and a domain with accents", "Ödön Űr <odon@példa.hu>", "=?UTF-8?B?w5Zkw7ZuIMWwcg==?= <odon@xn--plda-bpa.hu>" },
        { "an ASCII name with a comma and a domain with accents", "\"Smith, John\" <john@példa.hu>", "\"Smith, John\" <john@xn--plda-bpa.hu>" },
        { "a name with accents and a domain with no Punycode", "Ödön Űr <odon@-példa.hu>", "Ödön Űr <odon@-példa.hu>" },
    };

    [Fact]
    public async Task SendAsync_Email_SendsOneRequestWithTheAddressesTheSubjectAndTheBodiesInUtf8()
    {
        // Arrange
        Driver.Accepts("ses-1");
        var email = TestMessages.AnEmail(
            to: [An("client1@example.com"), An("client2@example.com")], subject: "Ödön Űr rendelése", cc: [An("cc1@example.com"), An("cc2@example.com")],
            bcc: [An("bcc1@example.com"), An("bcc2@example.com")], replyTo: [An("support@example.com"), An("help@example.com")]);

        // Act
        await Client.SendAsync(Guid.NewGuid(), email, [], Ct);

        // Assert
        var request = SentRequest();
        Assert.Equal(TextsOf(email.To), request.Destination.ToAddresses);
        Assert.Equal(TextsOf(email.Cc!), request.Destination.CcAddresses);
        Assert.Equal(TextsOf(email.Bcc!), request.Destination.BccAddresses);
        Assert.Equal(TextsOf(email.ReplyTo!), request.ReplyToAddresses);
        Assert.Equal(
            (email.Subject, "UTF-8", email.HtmlBody, "UTF-8", email.TextBody, "UTF-8"),
            (request.Content.Simple.Subject.Data, request.Content.Simple.Subject.Charset, request.Content.Simple.Body.Html.Data,
             request.Content.Simple.Body.Html.Charset, request.Content.Simple.Body.Text.Data, request.Content.Simple.Body.Text.Charset));
    }

    [Fact]
    public async Task SendAsync_OutgoingMessageId_WritesItIntoTheEmailTagMsgHatchId()
    {
        // Arrange
        Driver.Accepts("ses-1");
        var id = Guid.NewGuid();

        // Act
        await Client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        var tag = Assert.Single(SentRequest().EmailTags);
        Assert.Equal(("msghatch-id", id.ToString()), (tag.Name, tag.Value));
    }

    [Fact]
    public async Task SendAsync_EmailWithNoHtmlBody_SendsOnlyTheTextBody()
    {
        // Arrange
        Driver.Accepts("ses-1");

        // Act
        await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail() with { HtmlBody = null }, [], Ct);

        // Assert
        var body = SentRequest().Content.Simple.Body;
        Assert.Equal((true, "Order 1001"), (body.Html is null, body.Text.Data));
    }

    [Theory]
    [MemberData(nameof(SenderAddressRows))]
    public async Task SendAsync_SenderOfTheOptions_SendsFromTheSenderAddress(string row, string senderEmail, string? senderName, string expected)
    {
        // Arrange
        Driver.Accepts("ses-1");
        await using var services = SesHost.Build(_ses, new AmazonSesOptions { SenderEmail = senderEmail, SenderName = senderName });
        var client = services.GetRequiredService<IEmailClient>();

        // Act
        await client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((row, expected), (row, SentRequest().FromEmailAddress));
    }

    [Fact]
    public async Task SendAsync_EmailWithASenderAddress_SendsFromTheAddressOfTheEmail()
    {
        // Arrange
        Driver.Accepts("ses-1");
        var email = TestMessages.AnEmail() with { From = An("Sales <sales@example.com>") };

        // Act
        await Client.SendAsync(Guid.NewGuid(), email, [], Ct);

        // Assert
        Assert.Equal(email.From?.ToString(), SentRequest().FromEmailAddress);
    }

    [Theory]
    [MemberData(nameof(AddressFormRows))]
    public async Task SendAsync_AddressInEachField_SendsItInTheFormThatSesAccepts_D355(string row, string address, string expected)
    {
        // Arrange
        Driver.Accepts("ses-1");
        var email = TestMessages.AnEmail(to: [An(address)], cc: [An(address)], bcc: [An(address)], replyTo: [An(address)], from: An(address));

        // Act
        await Client.SendAsync(Guid.NewGuid(), email, [], Ct);

        // Assert
        var request = SentRequest();
        Assert.Equal(
            (row, expected, expected, expected, expected, expected),
            (row, request.FromEmailAddress, Assert.Single(request.Destination.ToAddresses), Assert.Single(request.Destination.CcAddresses),
             Assert.Single(request.Destination.BccAddresses), Assert.Single(request.ReplyToAddresses)));
    }

    [Fact]
    public async Task SendAsync_EmailWithNoCopiesAndNoReplyTo_SendsNoListForThem()
    {
        // Arrange
        Driver.Accepts("ses-1");

        // Act
        await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        var request = SentRequest();
        Assert.Equal(
            ((List<string>?)null, (List<string>?)null, (List<string>?)null),
            (request.Destination.CcAddresses, request.Destination.BccAddresses, request.ReplyToAddresses));
    }

    [Theory]
    [MemberData(nameof(ExceptionRows))]
    public async Task SendAsync_SesException_ReturnsTheErrorTypeOfTheException(string row, Exception exception, int expectedCode)
    {
        // Arrange
        _ses.SendEmailAsync(default!, Ct).ThrowsAsyncForAnyArgs(exception);
        var id = Guid.NewGuid();

        // Act
        var result = await Client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((row, (int?)expectedCode), (row, result.Failure?.Type.Code));
        await _ses.Received(1).SendEmailAsync(Arg.Is<SendEmailRequest>(r => r.EmailTags[0].Value == id.ToString()), Ct);
    }

    [Fact]
    public async Task SendAsync_ClassifierKnowsTheException_ReturnsItsErrorTypeBeforeTheBuiltInMapping()
    {
        // Arrange
        await using var services = SesHost.Build(_ses, AnOptions(), null, new SesConflictClassifier());
        var client = services.GetRequiredService<IEmailClient>();
        _ses.SendEmailAsync(default!, Ct).ThrowsAsyncForAnyArgs(new HttpRequestException());
        var id = Guid.NewGuid();

        // Act
        var result = await client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Conflict, result.Failure?.Type);
        await _ses.Received(1).SendEmailAsync(Arg.Is<SendEmailRequest>(r => r.EmailTags[0].Value == id.ToString()), Ct);
    }

    [Fact]
    public async Task SendAsync_CancelledTokenAndAClassifier_ReturnsOperationCancelled()
    {
        // Arrange
        await using var services = SesHost.Build(_ses, AnOptions(), null, new SesConflictClassifier());
        var client = services.GetRequiredService<IEmailClient>();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await stop.CancelAsync();
        _ses.SendEmailAsync(default!, Ct).ThrowsAsyncForAnyArgs(new OperationCanceledException());
        var id = Guid.NewGuid();

        // Act
        var result = await client.SendAsync(id, TestMessages.AnEmail(), [], stop.Token);

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled, result.Failure?.Type);
        await _ses.Received(1).SendEmailAsync(Arg.Is<SendEmailRequest>(r => r.EmailTags[0].Value == id.ToString()), stop.Token);
    }

    [Theory]
    [MemberData(nameof(AccountErrorRows))]
    public async Task SendAsync_ErrorOfTheAccount_LogsACriticalRecordWithNoAddress(string row, Exception exception)
    {
        // Arrange
        _ses.SendEmailAsync(default!, Ct).ThrowsAsyncForAnyArgs(exception);
        var id = Guid.NewGuid();

        // Act
        await Client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal((row, LogLevel.Critical, 2100, false), (row, record.Level, record.Id.Id, record.Message.Contains(_address, StringComparison.Ordinal)));
        await _ses.Received(1).SendEmailAsync(Arg.Is<SendEmailRequest>(r => r.EmailTags[0].Value == id.ToString()), Ct);
    }

    [Fact]
    public async Task SendAsync_MailFromDomainNotVerified_GivesUnavailableAndTheCriticalEvent2103_D578()
    {
        // Arrange
        _ses.SendEmailAsync(default!, Ct).ThrowsAsyncForAnyArgs(new MailFromDomainNotVerifiedException($"The domain of {_address} is not verified."));
        var id = Guid.NewGuid();

        // Act
        var result = await Client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal(
            (FailureTypes.Unavailable, LogLevel.Critical, 2103, id.ToString(), nameof(MailFromDomainNotVerifiedException), false),
            (result.Failure?.Type, record.Level, record.Id.Id, record.GetStructuredStateValue("OutgoingMessageId"), record.GetStructuredStateValue("Reason"),
                record.Message.Contains(_address, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task SendAsync_RejectedMessage_LogsNothing()
    {
        // Arrange
        Driver.Fails(FailureTypes.Rejected);
        var id = Guid.NewGuid();

        // Act
        await Client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Empty(_logger.Collector.GetSnapshot());
        await _ses.Received(1).SendEmailAsync(Arg.Is<SendEmailRequest>(r => r.EmailTags[0].Value == id.ToString()), Ct);
    }

    [Fact]
    public async Task SendAsync_SesExceptionWithAnAddress_ReturnsAnErrorMessageWithNoAddress()
    {
        // Arrange
        Driver.Fails(FailureTypes.Rejected);
        var id = Guid.NewGuid();

        // Act
        var result = await Client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.DoesNotContain(_address, result.Failure?.Message ?? _address, StringComparison.Ordinal);
        await _ses.Received(1).SendEmailAsync(Arg.Is<SendEmailRequest>(r => r.EmailTags[0].Value == id.ToString()), Ct);
    }

    [Fact]
    public async Task CheckHealthAsync_NoNetwork_ReturnsUnavailable()
    {
        // Arrange
        _ses.GetAccountAsync(default!, Ct).ThrowsAsyncForAnyArgs(new HttpRequestException("No connection."));

        // Act
        var error = await Client.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
        await _ses.Received(1).GetAccountAsync(Arg.Any<GetAccountRequest>(), Ct);
    }

    [Fact]
    public async Task CheckHealthAsync_NoPermissionToReadTheAccount_ReturnsUnavailableAndLogsTheErrorCode_G3()
    {
        // Arrange
        _ses.GetAccountAsync(default!, Ct).ThrowsAsyncForAnyArgs(AnAccessDenied());

        // Act
        var error = await Client.CheckHealthAsync(Ct);

        // Assert
        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal((FailureTypes.Unavailable, 2100, "AccessDeniedException"), (error?.Type, record.Id.Id, record.GetStructuredStateValue("Reason")));
        await _ses.Received(1).GetAccountAsync(Arg.Any<GetAccountRequest>(), Ct);
    }

    [Fact]
    public async Task SendAsync_RefusedCredentials_LogsTheCriticalRecord2101WithTheAwsErrorCodeAndNoTextOfTheException_D450()
    {
        // Arrange
        _ses.SendEmailAsync(default!, Ct).ThrowsAsyncForAnyArgs(ARefusedCredential("UnrecognizedClientException"));
        var id = Guid.NewGuid();

        // Act
        var result = await Client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal(
            (LogLevel.Critical, 2101, "UnrecognizedClientException", false, false),
            (record.Level, record.Id.Id, record.GetStructuredStateValue("Reason"), record.Message.Contains(_address, StringComparison.Ordinal),
                (result.Failure?.Message ?? _address).Contains(_address, StringComparison.Ordinal)));
        await _ses.Received(1).SendEmailAsync(Arg.Is<SendEmailRequest>(r => r.EmailTags[0].Value == id.ToString()), Ct);
    }

    [Theory]
    [MemberData(nameof(RefusedCredentialCodeRows))]
    public async Task SendAsync_RefusedCredentialsOfTheRealSdk_ReturnsUnauthenticated_D446(string code)
    {
        // Arrange
        using var ses = FakeSesHttp.ClientThatAnswers(HttpStatusCode.Forbidden, code, new Dictionary<string, string>());
        await using var services = SesHost.Build(ses, AnOptions());
        var client = services.GetRequiredService<IEmailClient>();

        // Act
        var result = await client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((code, FailureTypes.Unauthenticated), (code, result.Failure?.Type));
    }

    [Fact]
    public async Task CheckHealthAsync_RefusedCredentialsOfTheRealSdk_ReturnsUnauthenticated_D446()
    {
        // Arrange
        using var ses = FakeSesHttp.ClientThatAnswers(HttpStatusCode.Forbidden, "UnrecognizedClientException", new Dictionary<string, string>());
        await using var services = SesHost.Build(ses, AnOptions());
        var client = services.GetRequiredService<IEmailClient>();

        // Act
        var error = await client.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unauthenticated, error?.Type);
    }

    [Fact]
    public async Task SendAsync_FailedCredentialSource_LogsTheCriticalRecord2102WithTheNameOfTheExceptionTypeAndNoTextOfTheException_D450()
    {
        // Arrange
        _ses.SendEmailAsync(default!, Ct).ThrowsAsyncForAnyArgs(new ProfileNotFoundException($"The profile {_address} is not in the credentials file."));
        var id = Guid.NewGuid();

        // Act
        var result = await Client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        var record = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal(
            (LogLevel.Critical, 2102, "ProfileNotFoundException", false, false),
            (record.Level, record.Id.Id, record.GetStructuredStateValue("Reason"), record.Message.Contains(_address, StringComparison.Ordinal),
                (result.Failure?.Message ?? _address).Contains(_address, StringComparison.Ordinal)));
        await _ses.Received(1).SendEmailAsync(Arg.Is<SendEmailRequest>(r => r.EmailTags[0].Value == id.ToString()), Ct);
    }

    [Fact]
    public async Task SendAsync_NoAwsCredentials_ReturnsCredentialsUnavailableAndSendsNoRequest_D449()
    {
        // Arrange
        using var handler = new FakeSesHttp.Handler(HttpStatusCode.Forbidden, "UnrecognizedClientException", new Dictionary<string, string>());
        using var ses = FakeSesHttp.ClientWithTheDefaultCredentials(handler);
        await using var services = SesHost.Build(ses, AnOptions());
        var client = services.GetRequiredService<IEmailClient>();

        // Act
        var result = await client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((FailureTypes.CredentialsUnavailable, 0), (result.Failure?.Type, handler.Requests));
    }

    [Fact]
    public async Task CheckHealthAsync_NoAwsCredentials_ReturnsCredentialsUnavailableAndSendsNoRequest_D449()
    {
        // Arrange
        using var handler = new FakeSesHttp.Handler(HttpStatusCode.Forbidden, "UnrecognizedClientException", new Dictionary<string, string>());
        using var ses = FakeSesHttp.ClientWithTheDefaultCredentials(handler);
        await using var services = SesHost.Build(ses, AnOptions());
        var client = services.GetRequiredService<IEmailClient>();

        // Act
        var error = await client.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal((FailureTypes.CredentialsUnavailable, 0), (error?.Type, handler.Requests));
    }

    [Fact]
    public async Task CheckHealthAsync_ResponseWithNoSendingEnabled_ReturnsNull()
    {
        // Arrange
        _ses.GetAccountAsync(default!, Ct).ReturnsForAnyArgs(Task.FromResult(new GetAccountResponse()));

        // Act
        var error = await Client.CheckHealthAsync(Ct);

        // Assert
        Assert.Null(error);
        await _ses.Received(1).GetAccountAsync(Arg.Any<GetAccountRequest>(), Ct);
    }

    [Theory]
    [MemberData(nameof(WaitHeaderRows))]
    public async Task SendAsync_ThrottleOfTheRealSdk_ReturnsRateLimitedWithTheWaitOfTheHeaders(
        string row, string? amazonHeader, string? standardHeader, double? expectedSeconds)
    {
        // Arrange
        var headers = new Dictionary<string, string?> { ["x-amz-retry-after"] = amazonHeader, ["Retry-After"] = standardHeader }
            .Where(static header => header.Value is not null)
            .ToDictionary(static header => header.Key, static header => header.Value!, StringComparer.Ordinal);
        using var ses = FakeSesHttp.ClientThatAnswers(HttpStatusCode.TooManyRequests, "TooManyRequestsException", headers);
        await using var services = SesHost.Build(ses, AnOptions());
        var client = services.GetRequiredService<IEmailClient>();

        // Act
        var result = await client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(
            (row, FailureTypes.RateLimited, expectedSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null),
            (row, result.Failure?.Type, result.Failure?.RetryAfter));
    }

    private static AmazonSesOptions AnOptions() => new() { SenderEmail = "noreply@example.com", SenderName = "Example" };

    private static AmazonSimpleEmailServiceV2Exception AnAccessDenied() =>
        new($"User {_address} is not authorized to perform this action.", AwsErrorType.Sender, "AccessDeniedException", "request-1", HttpStatusCode.Forbidden);

    private static AmazonSimpleEmailServiceV2Exception AnAuthorizationError(string errorCode, int statusCode) =>
        new($"User {_address} is not authorized to perform this action.", AwsErrorType.Sender, errorCode, "request-1", (HttpStatusCode)statusCode);

    private static AmazonSimpleEmailServiceV2Exception ARefusedCredential(string errorCode) =>
        new($"The security token of {_address} is not valid.", AwsErrorType.Sender, errorCode, "request-1", HttpStatusCode.Forbidden);

    private static AmazonSimpleEmailServiceV2Exception AnHttpError(int statusCode) =>
        new("HTTP error.", AwsErrorType.Receiver, "InternalFailure", "request-1", (HttpStatusCode)statusCode);

    private SendEmailRequest SentRequest() => (SendEmailRequest)_ses.ReceivedCalls().Single().GetArguments()[0]!;

    private static string[] TextsOf(IReadOnlyList<EmailAddress> addresses) => [.. addresses.Select(static address => address.ToString())];

    [Fact]
    public async Task SendAsync_EmailWithTwoAttachments_SendsEachFileAsAnAttachmentOfTheSimpleContent_D611()
    {
        // Arrange
        Driver.Accepts("ses-1");
        EmailAttachmentContent[] files =
        [
            new("terms.pdf", "application/pdf", new MemoryStream("terms"u8.ToArray())),
            new("invite.ics", "text/calendar", new MemoryStream("BEGIN"u8.ToArray())),
        ];

        // Act
        await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), files, Ct);

        // Assert
        Assert.Equal(
            "terms.pdf application/pdf ATTACHMENT terms; invite.ics text/calendar ATTACHMENT BEGIN",
            string.Join("; ", SentRequest().Content.Simple.Attachments.Select(static file =>
                $"{file.FileName} {file.ContentType} {file.ContentDisposition} {Encoding.UTF8.GetString(file.RawContent.ToArray())}")));
    }

    [Fact]
    public async Task SendAsync_EmailWithNoAttachment_SendsNoAttachmentList_D611()
    {
        // Arrange
        Driver.Accepts("ses-1");

        // Act
        await Client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Null(SentRequest().Content.Simple.Attachments);
    }
}
