using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using MimeKit;
using MsgHatch.Channels.Email.Smtp.Tests.Unit.TestTypes;
using MsgHatch.Channels.Email.Tests.Unit.Contracts;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using NSubstitute;
using DomainTestHost = MsgHatch.Tests.Unit.TestTypes.TestHost;
using SmtpConflictClassifier = MsgHatch.Tests.Unit.TestTypes.ConflictClassifier<MsgHatch.Channels.Email.Smtp.SmtpEmailClient>;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestAddresses;

namespace MsgHatch.Channels.Email.Smtp.Tests.Unit;

/// <summary>
/// The SMTP client: the use cases of the email client contract on <see cref="FakeSmtpServer"/>, and the rules that only
/// SMTP has: the email, the receipt of the reply, TLS, and the login.
/// </summary>
public sealed class SmtpEmailClientUnitTests : EmailClientTestsBase<SmtpEmailClient>, IAsyncDisposable
{
    private static readonly Guid _messageId = Guid.Parse("7d2e4b1a-5c3f-4a9e-8b10-4f6a2d9c0e31");

    private readonly SmtpTestDriver _driver;

    public SmtpEmailClientUnitTests()
        : this(new SmtpTestDriver())
    {
    }

    private SmtpEmailClientUnitTests(SmtpTestDriver driver)
        : base(driver.NewClient(), driver)
    {
        _driver = driver;
    }

    public static TheoryData<string, string, string?, string> ReplyRows => new()
    {
        { "Postfix and Mailpit", "250 2.0.0 Ok: queued as 4FQX2", "4FQX2", "2.0.0 Ok: queued as 4FQX2" },
        { "the SMTP interface of Amazon SES", "250 Ok 0100018c5e0f4c2f-7d2e4b1a-000000", "0100018c5e0f4c2f-7d2e4b1a-000000", "Ok 0100018c5e0f4c2f-7d2e4b1a-000000" },
        { "a form that no source confirms", "250 2.0.0 OK <a1@example.com> [Hostname=AM0PR01MB1234]", null, "2.0.0 OK <a1@example.com> [Hostname=AM0PR01MB1234]" },
        { "a reply with no id", "250 2.0.0 Ok: queued", null, "2.0.0 Ok: queued" },
    };

    public static TheoryData<string, string, string, int> ErrorReplyRows => new()
    {
        { "D407: a refused recipient fails the whole email", "RCPT", "550 5.1.1 <zoe@example.com> Unknown user", 403 },
        { "a 452 to RCPT TO", "RCPT", "452 4.5.3 Too many recipients", 503 },
        { "a 451 to MAIL FROM", "MAIL", "451 4.3.0 Try again later", 503 },
        { "a 554 to the end of the email", FakeSmtpServer.End, "554 5.6.0 Message rejected", 403 },
        { "a 421 to the end of the email", FakeSmtpServer.End, "421 4.4.2 Timeout", 503 },
    };

    public static TheoryData<string, string, int, bool> IdleRows => new()
    {
        { "1 tick less than the idle timeout keeps the connection", "00:00:59.9999999", 1, false },
        { "the idle timeout closes the connection with QUIT", "00:01:00", 2, true },
    };

    public static TheoryData<string, string, string[], string?> RefusedLoginRows => new()
    {
        { "a 535 to AUTH", "AUTH", ["535 5.7.8 Bad credentials", "535 5.7.8 Bad credentials"], "shop" },
        { "a 550 to AUTH of Exchange Online with Basic authentication", "AUTH", ["550 5.7.30 Basic authentication is not supported for Client Submission", "550 5.7.30 Basic authentication is not supported for Client Submission"], "shop" },
        { "a 530 to MAIL FROM with no login", "MAIL", ["530 5.7.0 Authentication required"], null },
        { "a 535 to MAIL FROM", "MAIL", ["535 5.7.8 Authentication credentials invalid"], null },
    };

    public static TheoryData<string, string?, string?, string> BodyRows => new()
    {
        { "two bodies", "<p>Order 1001</p>", "Order 1001", "multipart/alternative" },
        { "the text body only", null, "Order 1001", "text/plain" },
        { "the HTML body only", "<p>Order 1001</p>", null, "text/html" },
    };

    private FakeSmtpServer Server => _driver.Server;

    public ValueTask DisposeAsync() => _driver.DisposeAsync();

    [Fact]
    public async Task SendAsync_EmailWithNoFrom_SendsTheSenderOfTheOptions()
    {
        // Arrange
        var email = TestMessages.AnEmail();

        // Act
        await Client.SendAsync(_messageId, email, [], Ct);

        // Assert
        var session = Assert.Single(Server.Sessions);
        Assert.Equal("<noreply@example.com>", session.MailFrom);
        Assert.Equal([("Example Shop", "noreply@example.com")], MailboxesOf(EmailOf(session).From));
    }

    [Fact]
    public async Task SendAsync_EmailWithFrom_SendsItsFromAddress()
    {
        // Arrange
        var email = TestMessages.AnEmail(from: An("Support <support@example.com>"));

        // Act
        await Client.SendAsync(_messageId, email, [], Ct);

        // Assert
        var session = Assert.Single(Server.Sessions);
        Assert.Equal("<support@example.com>", session.MailFrom);
        Assert.Equal([("Support", "support@example.com")], MailboxesOf(EmailOf(session).From));
    }

    [Fact]
    public async Task SendAsync_EmailWithToCcAndReplyTo_WritesTheirHeadersAndTheSubject()
    {
        // Arrange
        var email = TestMessages.AnEmail(
            to: [An("Ann <ann@example.com>"), An("bob@example.com")], subject: "Order 1001 shipped",
            cc: [An("cc1@example.com"), An("cc2@example.com")], replyTo: [An("Help <help@example.com>"), An("sales@example.com")]);

        // Act
        await Client.SendAsync(_messageId, email, [], Ct);

        // Assert
        var sent = EmailOf(Assert.Single(Server.Sessions));
        Assert.Equal([("Ann", "ann@example.com"), (null, "bob@example.com")], MailboxesOf(sent.To));
        Assert.Equal([(null, "cc1@example.com"), (null, "cc2@example.com")], MailboxesOf(sent.Cc));
        Assert.Equal([("Help", "help@example.com"), (null, "sales@example.com")], MailboxesOf(sent.ReplyTo));
        Assert.Equal("Order 1001 shipped", sent.Subject);
    }

    [Fact]
    public async Task SendAsync_EmailWithBcc_SendsEachAddressInRcptToAndWritesNoBccHeader()
    {
        // Arrange
        var email = TestMessages.AnEmail(to: [An("to@example.com")], cc: [An("cc@example.com")], bcc: [An("bcc1@example.com"), An("bcc2@example.com")]);

        // Act
        await Client.SendAsync(_messageId, email, [], Ct);

        // Assert
        var session = Assert.Single(Server.Sessions);
        Assert.Equal(["<to@example.com>", "<cc@example.com>", "<bcc1@example.com>", "<bcc2@example.com>"], session.Recipients);
        Assert.DoesNotContain(EmailOf(session).Headers, static header => header.Id == HeaderId.Bcc);
    }

    [Fact]
    public async Task SendAsync_DisplayNameWithAccentedLetters_WritesTheNameAsAnEncodedWordOfRfc2047()
    {
        // Arrange
        var email = TestMessages.AnEmail(to: [An("Zoé Ősz <zoe@example.com>")]);

        // Act
        await Client.SendAsync(_messageId, email, [], Ct);

        // Assert
        var data = Assert.Single(Assert.Single(Server.Sessions).Data);
        var to = Assert.Single(data.Split("\r\n"), static line => line.StartsWith("To:", StringComparison.Ordinal));
        Assert.Equal(
            (true, "Zoé Ősz"),
            (to.Contains("=?utf-8?", StringComparison.OrdinalIgnoreCase) && to.All(static c => c < 128), Assert.Single(EmailOf(data).To.Mailboxes).Name));
    }

    [Theory]
    [MemberData(nameof(BodyRows))]
    public async Task SendAsync_Bodies_SendsTheirMimeType(string row, string? htmlBody, string? textBody, string expected)
    {
        // Arrange
        var email = TestMessages.AnEmail() with { HtmlBody = htmlBody, TextBody = textBody };

        // Act
        await Client.SendAsync(_messageId, email, [], Ct);

        // Assert
        Assert.Equal((row, expected), (row, EmailOf(Assert.Single(Server.Sessions)).Body!.ContentType.MimeType));
    }

    [Theory]
    [InlineData("an ASCII domain", "Shop <noreply@example.com>", "7d2e4b1a-5c3f-4a9e-8b10-4f6a2d9c0e31@example.com")]
    [InlineData("a domain with accented letters", "Shop <noreply@bücher.example>", "7d2e4b1a-5c3f-4a9e-8b10-4f6a2d9c0e31@xn--bcher-kva.example")]
    public async Task SendAsync_Email_SetsTheMessageIdOfTheOutgoingMessageAndTheDomainOfTheSender_D409(string row, string from, string expected)
    {
        // Arrange
        var email = TestMessages.AnEmail(from: An(from));

        // Act
        await Client.SendAsync(_messageId, email, [], Ct);

        // Assert
        Assert.Equal((row, expected), (row, EmailOf(Assert.Single(Server.Sessions)).MessageId));
    }

    [Theory]
    [MemberData(nameof(ReplyRows))]
    public async Task SendAsync_ReplyToTheEndOfTheEmail_GivesTheResponseAndTheIdOfAConfirmedForm_D409(
        string row, string reply, string? expectedId, string expectedResponse)
    {
        // Arrange
        Server.Replies(FakeSmtpServer.End, reply);

        // Act
        var result = await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((row, expectedId, expectedResponse), (row, result.Value.ProviderMessageId, result.Value.ProviderResponse));
    }

    [Fact]
    public async Task SendAsync_StartTlsWithTheThumbprintOfTheCertificate_SendsTheEmailOverTls_D405()
    {
        // Arrange
        using var certificate = TestCertificates.ASelfSignedServerCertificate();
        await using var server = new FakeSmtpServer(certificate, offersStartTls: true, offersAuth: false);
        var client = ClientOf(server, o => { o.Tls = SmtpTls.StartTls; o.ServerCertificateThumbprint = TestCertificates.ThumbprintOf(certificate); });

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        var session = Assert.Single(server.Sessions);
        Assert.Equal((false, true, 1), (result.IsFailure, session.Tls, session.Data.Count));
    }

    [Fact]
    public async Task SendAsync_ImplicitTlsWithTheThumbprintOfTheCertificate_SendsTheEmailOverTls_D405()
    {
        // Arrange
        using var certificate = TestCertificates.ASelfSignedServerCertificate();
        await using var server = new FakeSmtpServer(certificate, implicitTls: true, offersAuth: false);
        var client = ClientOf(server, o => { o.Tls = SmtpTls.Implicit; o.ServerCertificateThumbprint = TestCertificates.ThumbprintOf(certificate); });

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        var session = Assert.Single(server.Sessions);
        Assert.Equal((false, true, 1), (result.IsFailure, session.Tls, session.Data.Count));
    }

    [Fact]
    public async Task SendAsync_UserNameAndPassword_LogsInBeforeTheEmail_D408()
    {
        // Arrange
        using var certificate = TestCertificates.ASelfSignedServerCertificate();
        await using var server = new FakeSmtpServer(certificate, offersStartTls: true);
        var client = ClientOf(server, o =>
        {
            o.Tls = SmtpTls.StartTls;
            o.ServerCertificateThumbprint = TestCertificates.ThumbprintOf(certificate);
            o.UserName = "shop";
            o.Password = "secret";
        });

        // Act
        await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        var session = Assert.Single(server.Sessions);
        Assert.Equal(("PLAIN \0shop\0secret", 1), (session.Login, session.Data.Count));
    }

    [Fact]
    public async Task SendAsync_NoUserName_SendsNoAuth_D408()
    {
        // Arrange
        await using var server = new FakeSmtpServer(offersAuth: true);
        var client = ClientOf(server);

        // Act
        await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        var session = Assert.Single(server.Sessions);
        Assert.Equal((0, 1), (session.Commands.Count(static command => command.StartsWith("AUTH", StringComparison.Ordinal)), session.Data.Count));
    }

    [Theory]
    [MemberData(nameof(ErrorReplyRows))]
    public async Task SendAsync_ErrorReply_GivesTheErrorOfItsClassWithNoTextOfTheReply_D407(string row, string verb, string reply, int expectedCode)
    {
        // Arrange
        Server.Replies(verb, reply);

        // Act
        var result = await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((row, expectedCode, false), (row, result.Failure?.Type.Code, result.Failure?.Message?.Contains('@', StringComparison.Ordinal)));
    }

    [Fact]
    public async Task SendAsync_RefusedRecipient_SendsNoData_D407()
    {
        // Arrange
        var email = TestMessages.AnEmail(to: [An("ann@example.com"), An("bob@example.com")]);
        Server.Replies("RCPT", "250 2.1.5 Ok", "550 5.1.1 Unknown user");

        // Act
        await Client.SendAsync(_messageId, email, [], Ct);

        // Assert
        var session = Assert.Single(Server.Sessions);
        Assert.Equal((0, 0), (session.Data.Count, session.Commands.Count(static command => command == "DATA")));
    }

    [Theory]
    [MemberData(nameof(RefusedLoginRows))]
    public async Task SendAsync_RefusedLogin_GivesUnauthenticatedAndTheCriticalEvent3500_D440(string row, string verb, string[] replies, string? userName)
    {
        // Arrange
        using var certificate = TestCertificates.ASelfSignedServerCertificate();
        await using var server = new FakeSmtpServer(certificate, offersStartTls: true);
        server.Replies(verb, replies);
        var logger = new FakeLogger<SmtpEmailClient>();
        var client = ClientOf(server, o => WithLogin(o, certificate, userName), logger);

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((row, FailureTypes.Unauthenticated, 3500, LogLevel.Critical), (row, result.Failure?.Type, logger.LatestRecord.Id.Id, logger.LatestRecord.Level));
    }

    [Fact]
    public async Task SendAsync_ServerWithNoStartTls_GivesUnavailableAndTheCriticalEvent3501_D404()
    {
        // Arrange
        await using var server = new FakeSmtpServer(offersAuth: false);
        var logger = new FakeLogger<SmtpEmailClient>();
        var client = ClientOf(server, static o => o.Tls = SmtpTls.StartTls, logger);

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(
            (FailureTypes.Unavailable, 3501, LogLevel.Critical, 0),
            (result.Failure?.Type, logger.LatestRecord.Id.Id, logger.LatestRecord.Level, Assert.Single(server.Sessions).Data.Count));
    }

    [Theory]
    [InlineData("a 550 to MAIL FROM", "550 5.7.1 Sender not allowed", 550)]
    [InlineData("a 553 to MAIL FROM", "553 5.7.1 Sender address rejected", 553)]
    public async Task SendAsync_ServerRefusesTheSender_GivesUnavailableAndTheCriticalEvent3503_D578(string row, string reply, int status)
    {
        // Arrange
        Server.Replies("MAIL", reply);
        var logger = new FakeLogger<SmtpEmailClient>();
        var client = ClientOf(Server, logger: logger);

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        var record = logger.LatestRecord;
        Assert.Equal(
            (row, FailureTypes.Unavailable, 3503, LogLevel.Critical, _messageId.ToString(), status.ToString(CultureInfo.InvariantCulture)),
            (row, result.Failure?.Type, record.Id.Id, record.Level, record.GetStructuredStateValue("OutgoingMessageId"), record.GetStructuredStateValue("Status")));
    }

    [Fact]
    public async Task SendAsync_ServerRefusesTheSenderWith451_GivesUnavailableAndNoCriticalEvent_D578()
    {
        // Arrange
        Server.Replies("MAIL", "451 4.3.0 Try again later");
        var logger = new FakeLogger<SmtpEmailClient>();
        var client = ClientOf(Server, logger: logger);

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, 0), (result.Failure?.Type, logger.Collector.GetSnapshot().Count));
    }

    [Fact]
    public async Task SendAsync_ServerRefusesTheSizeWith552_GivesRejectedAndNoCriticalEvent_D578()
    {
        // Arrange
        Server.Replies("MAIL", "552 5.3.4 Message size exceeds the limit");
        var logger = new FakeLogger<SmtpEmailClient>();
        var client = ClientOf(Server, logger: logger);

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((FailureTypes.Rejected, 0), (result.Failure?.Type, logger.Collector.GetSnapshot().Count));
    }

    [Fact]
    public async Task SendAsync_ServerRefusesTheRecipient_GivesRejectedAndNoCriticalEvent_D578()
    {
        // Arrange
        Server.Replies("RCPT", "550 5.1.1 Unknown user");
        var logger = new FakeLogger<SmtpEmailClient>();
        var client = ClientOf(Server, logger: logger);

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((FailureTypes.Rejected, 0), (result.Failure?.Type, logger.Collector.GetSnapshot().Count));
    }

    [Fact]
    public async Task SendAsync_ServerWithNoAuthenticationAndALogin_GivesUnauthenticatedAndTheCriticalEvent3500_D581()
    {
        // Arrange
        var logger = new FakeLogger<SmtpEmailClient>();
        var client = ClientOf(Server, static o => (o.UserName, o.Password) = ("shop", "secret"), logger);

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        var record = logger.LatestRecord;
        Assert.Equal(
            (FailureTypes.Unauthenticated, 3500, LogLevel.Critical, nameof(NotSupportedException), 0),
            (result.Failure?.Type, record.Id.Id, record.Level, record.GetStructuredStateValue("Reason"), Assert.Single(Server.Sessions).Data.Count));
    }

    [Fact]
    public async Task SendAsync_CertificateThatTheTrustStoreDoesNotHave_GivesUnavailableAndTheCriticalEvent3501_D405()
    {
        // Arrange
        using var certificate = TestCertificates.ASelfSignedServerCertificate();
        await using var server = new FakeSmtpServer(certificate, offersStartTls: true, offersAuth: false);
        var logger = new FakeLogger<SmtpEmailClient>();
        var client = ClientOf(server, static o => o.Tls = SmtpTls.StartTls, logger);

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, 3501, 0), (result.Failure?.Type, logger.LatestRecord.Id.Id, Assert.Single(server.Sessions).Data.Count));
    }

    [Fact]
    public async Task SendAsync_ServerClosesTheConnection_GivesUnavailable_D407()
    {
        // Arrange
        Server.ClosesAt("MAIL");

        // Act
        var result = await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
    }

    [Fact]
    public async Task SendAsync_ServerThatDoesNotAnswer_GivesUnavailableAfterTheTimeout_D407()
    {
        // Arrange
        await using var server = new FakeSmtpServer(offersAuth: false);
        server.HangsAt("MAIL");
        var client = ClientOf(server, static o => o.Timeout = TimeSpan.FromSeconds(1));

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
    }

    [Fact]
    public async Task SendAsync_ClassifierOfTheHost_WinsOverTheBuiltInMapping_D141()
    {
        // Arrange
        Server.Replies("RCPT", "550 5.1.1 Unknown user");
        var client = SmtpHost.ClientOf(SmtpTestOptions.For(Server), classifiers: [new SmtpConflictClassifier()]);

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Conflict, result.Failure?.Type);
    }

    [Fact]
    public async Task CheckHealthAsync_RefusedLogin_GivesUnauthenticated_D440()
    {
        // Arrange
        using var certificate = TestCertificates.ASelfSignedServerCertificate();
        await using var server = new FakeSmtpServer(certificate, offersStartTls: true);
        server.Replies("AUTH", "535 5.7.8 Bad credentials", "535 5.7.8 Bad credentials");
        var client = ClientOf(server, o => WithLogin(o, certificate, "shop"));

        // Act
        var error = await client.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unauthenticated, error?.Type);
    }

    [Fact]
    public async Task CheckHealthAsync_TokenSourceThatGivesAnError_GivesCredentialsUnavailableWithNoConnection_D440()
    {
        // Arrange
        var client = ClientOf(Server, static o => o.UserName = "shop", tokenSource: TokenSourceOf(new Failure(FailureTypes.Rejected)));

        // Act
        var error = await client.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal((FailureTypes.CredentialsUnavailable, 0), (error?.Type, Server.Sessions.Count));
    }

    [Fact]
    public async Task SendAsync_TwoSendsOneAfterTheOther_UseOneConnection_D406()
    {
        // Arrange
        await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Act
        var result = await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        var session = Assert.Single(Server.Sessions);
        Assert.Equal((false, 2, false), (result.IsFailure, session.Data.Count, session.Quit));
    }

    [Fact]
    public async Task SendAsync_TwoSendsAtTheSameTimeWithOneConnection_UseTheConnectionOneAfterTheOther_D406()
    {
        // Arrange
        var client = ClientOf(Server, static o => o.MaxConnections = 1);
        var hold = Server.HoldsAt(FakeSmtpServer.End);
        var first = client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct).AsTask();
        await hold.Reached.WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        var second = client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct).AsTask();
        hold.Release();
        var results = await Task.WhenAll(first, second);

        // Assert
        var session = Assert.Single(Server.Sessions);
        Assert.Equal((false, false, 2), (results[0].IsFailure, results[1].IsFailure, session.Data.Count));
    }

    [Theory]
    [MemberData(nameof(IdleRows))]
    public async Task SendAsync_ConnectionWithNoSendForTheIdleTimeout_ClosesWithQuitAndTheNextSendOpensANewOne_D406(
        string row, string idle, int expectedSessions, bool expectedQuit)
    {
        // Arrange
        var time = DomainTestHost.NewFakeTime();
        var client = ClientOf(Server, static o => o.IdleTimeout = TimeSpan.FromMinutes(1), timeProvider: time);
        await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);
        time.Advance(TimeSpan.Parse(idle, CultureInfo.InvariantCulture));

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((row, false, expectedSessions, expectedQuit), (row, result.IsFailure, Server.Sessions.Count, Server.Sessions[0].Quit));
    }

    [Fact]
    public async Task SendAsync_ExpiredIdleConnectionWhoseServerDoesNotAnswerQuit_SendsWithNoWaitAndClosesTheConnectionAt2Seconds_D579()
    {
        // Arrange
        var time = DomainTestHost.NewFakeTime();
        var client = ClientOf(Server, static o => (o.IdleTimeout, o.Timeout) = (TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)), timeProvider: time);
        await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);
        var quit = Server.HangsAt("QUIT");
        time.Advance(TimeSpan.FromMinutes(1));

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct).AsTask().WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);
        await quit.Reached.WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);
        time.Advance(TimeSpan.FromSeconds(2));

        // Assert
        await Server.Sessions[0].Closed.WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);
        Assert.Equal((false, 2, 1), (result.IsFailure, Server.Sessions.Count, Server.Sessions[1].Data.Count));
    }

    [Fact]
    public async Task DisposeAsync_BackgroundCloseOfAnExpiredConnection_WaitsUntilTheCloseEndsAtItsLimit_D579()
    {
        // Arrange
        var time = DomainTestHost.NewFakeTime();
        var client = ClientOf(Server, static o => (o.IdleTimeout, o.Timeout) = (TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)), timeProvider: time);
        await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);
        var quit = Server.HangsAt("QUIT");
        Server.ClosesAt("MAIL"); // the second send loses its new connection, so the dispose finds no idle connection
        time.Advance(TimeSpan.FromMinutes(1));
        await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct).AsTask().WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);
        await quit.Reached.WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        var disposing = client.DisposeAsync().AsTask();
        var endedBeforeTheLimit = disposing.IsCompleted;
        time.Advance(TimeSpan.FromSeconds(2));
        await disposing.WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.Equal((false, true), (endedBeforeTheLimit, disposing.IsCompletedSuccessfully));
    }

    [Fact]
    public async Task SendAsync_RefusedRecipient_KeepsTheConnectionForTheNextSend_D406()
    {
        // Arrange
        Server.Replies("RCPT", "550 5.1.1 Unknown user");
        await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Act
        var result = await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        var session = Assert.Single(Server.Sessions);
        Assert.Equal((false, 1), (result.IsFailure, session.Data.Count));
    }

    [Fact]
    public async Task SendAsync_LostConnection_IsNotTakenAgainAndTheNextSendOpensANewOne_D406()
    {
        // Arrange
        Server.ClosesAt("MAIL");
        await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Act
        var result = await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((false, 2), (result.IsFailure, Server.Sessions.Count));
    }

    [Fact]
    public async Task SendAsync_ServerClosedTheIdleConnection_SendsTheEmailOnANewConnection_D406()
    {
        // Arrange
        await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);
        Server.CloseConnections();

        // Act
        var result = await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((false, 2, 1), (result.IsFailure, Server.Sessions.Count, Server.Sessions[1].Data.Count));
    }

    [Fact]
    public async Task SendAsync_ServerRepliesWith421AndClosesTheIdleConnection_SendsTheEmailOnANewConnection_D406()
    {
        // Arrange
        await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);
        Server.RepliesAndClosesAt("MAIL", "421 4.4.2 localhost Error: timeout exceeded");

        // Act
        var result = await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((false, 2, 1), (result.IsFailure, Server.Sessions.Count, Server.Sessions[1].Data.Count));
    }

    [Fact]
    public async Task SendAsync_ServerClosedTheIdleConnectionAndClosesTheNewOne_GivesUnavailableAfterOneMoreTry_D406()
    {
        // Arrange
        await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);
        Server.CloseConnections();
        Server.ClosesAt("MAIL");

        // Act
        var result = await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, 2), (result.Failure?.Type, Server.Sessions.Count));
    }

    [Fact]
    public async Task SendAsync_ServerClosesANewConnection_GivesUnavailableWithNoSecondTry_D406()
    {
        // Arrange
        Server.ClosesAt("MAIL");

        // Act
        var result = await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, 1), (result.Failure?.Type, Server.Sessions.Count));
    }

    [Fact]
    public async Task SendAsync_IdleConnectionAndAReply451ToMailFrom_GivesUnavailableWithNoSecondTry_D406()
    {
        // Arrange
        await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);
        Server.Replies("MAIL", "451 4.3.0 Try again later");

        // Act
        var result = await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, 1), (result.Failure?.Type, Server.Sessions.Count));
    }

    [Fact]
    public async Task CheckHealthAsync_ServerClosedTheIdleConnection_SendsNoopOnANewConnection_D406()
    {
        // Arrange
        await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);
        Server.CloseConnections();

        // Act
        var error = await Client.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(((Failure?)null, 2, true), (error, Server.Sessions.Count, Server.Sessions[1].Commands.Contains("NOOP")));
    }

    [Fact]
    public async Task CheckHealthAsync_AfterASend_SendsNoopOnTheConnectionOfThePool_D406()
    {
        // Arrange
        await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Act
        var error = await Client.CheckHealthAsync(Ct);

        // Assert
        var session = Assert.Single(Server.Sessions);
        Assert.Equal(((Failure?)null, true), (error, session.Commands.Contains("NOOP")));
    }

    [Fact]
    public async Task DisposeAsync_IdleConnection_ClosesItWithQuitAndASecondDisposeDoesNothing_D406()
    {
        // Arrange
        await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Act
        await Client.DisposeAsync();
        var second = await Record.ExceptionAsync(async () => await Client.DisposeAsync());

        // Assert
        var session = Assert.Single(Server.Sessions);
        Assert.Equal((true, 1, (Exception?)null), (session.Quit, session.Commands.Count(static command => command == "QUIT"), second));
    }

    [Fact]
    public async Task Dispose_IdleConnection_ClosesItWithQuitAndASecondDisposeDoesNothing_D406()
    {
        // Arrange
        await Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Act
        Client.Dispose();
        var second = Record.Exception(Client.Dispose);

        // Assert
        var session = Assert.Single(Server.Sessions);
        Assert.Equal((true, 1, (Exception?)null), (session.Quit, session.Commands.Count(static command => command == "QUIT"), second));
    }

    [Fact]
    public async Task Dispose_ServerThatDoesNotAnswerQuit_GivesNoExceptionAfterTheTimeout_D406()
    {
        // Arrange
        var client = ClientOf(Server, static o => o.Timeout = TimeSpan.FromSeconds(1));
        await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);
        Server.HangsAt("QUIT");

        // Act
        var exception = Record.Exception(client.Dispose);

        // Assert
        Assert.Equal(((Exception?)null, true), (exception, Assert.Single(Server.Sessions).Quit));
    }

    [Fact]
    public async Task DisposeAsync_ConnectionThatASendUses_ClosesWithQuitAtTheEndOfTheSend_D406()
    {
        // Arrange
        var hold = Server.HoldsAt(FakeSmtpServer.End);
        var send = Client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct).AsTask();
        await hold.Reached.WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        await Client.DisposeAsync();
        hold.Release();
        var result = await send;

        // Assert
        Assert.Equal((false, true), (result.IsFailure, Assert.Single(Server.Sessions).Quit));
    }

    [Fact]
    public async Task DisposeAsync_ThreeIdleConnectionsAndNoReplyToQuit_SendsEachQuitAtOnceAndReturnsAfter2Seconds_D466()
    {
        // Arrange
        var time = DomainTestHost.NewFakeTime();
        var client = await AClientWithThreeIdleConnectionsAsync(time);
        Hang[] quits = [Server.HangsAt("QUIT"), Server.HangsAt("QUIT"), Server.HangsAt("QUIT")];

        // Act
        var disposing = client.DisposeAsync().AsTask();
        await Task.WhenAll(quits.Select(static quit => quit.Reached)).WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);
        time.Advance(TimeSpan.FromSeconds(2));

        // Assert
        await disposing.WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);
        await Task.WhenAll(Server.Sessions.Select(static session => session.Closed)).WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);
        Assert.Equal(3, Server.Sessions.Count(static session => session.Quit));
    }

    [Fact]
    public async Task Dispose_ThreeIdleConnectionsAndNoReplyToQuit_ReturnsAfter2SecondsInTotalAndClosesEachConnection_D466()
    {
        // Arrange
        var time = DomainTestHost.NewFakeTime();
        var client = await AClientWithThreeIdleConnectionsAsync(time);
        var firstQuit = Server.HangsAt("QUIT");
        Server.HangsAt("QUIT");
        Server.HangsAt("QUIT");

        // Act
        var disposing = Task.Run(client.Dispose, Ct);
        await firstQuit.Reached.WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);
        time.Advance(TimeSpan.FromSeconds(2));

        // Assert
        await disposing.WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);
        await Task.WhenAll(Server.Sessions.Select(static session => session.Closed)).WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);
        Assert.Equal(3, Server.Sessions.Count);
    }

    [Fact]
    public async Task SendAsync_TokenSource_LogsInWithXoauth2WithTheUserNameAndTheToken_D408()
    {
        // Arrange
        using var certificate = TestCertificates.ASelfSignedServerCertificate();
        await using var server = new FakeSmtpServer(certificate, offersStartTls: true);
        var client = ClientOf(server, o => WithTokenLogin(o, certificate), tokenSource: TokenSourceOf("token-1"));

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((false, "XOAUTH2 user=shop\u0001auth=Bearer token-1\u0001\u0001"), (result.IsFailure, Assert.Single(server.Sessions).Login));
    }

    [Fact]
    public async Task SendAsync_TokenSourceAndTwoSends_AsksForOneTokenForTheConnectionOfThePool_D408()
    {
        // Arrange
        using var certificate = TestCertificates.ASelfSignedServerCertificate();
        await using var server = new FakeSmtpServer(certificate, offersStartTls: true);
        var source = TokenSourceOf("token-1");
        var client = ClientOf(server, o => WithTokenLogin(o, certificate), tokenSource: source);
        await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Act
        await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        await source.Received(1).GetAccessTokenAsync(Arg.Any<CancellationToken>());
        Assert.Single(server.Sessions);
    }

    [Fact]
    public async Task SendAsync_TokenSourceAndALostConnection_AsksForANewTokenForTheNewConnection_D408()
    {
        // Arrange
        using var certificate = TestCertificates.ASelfSignedServerCertificate();
        await using var server = new FakeSmtpServer(certificate, offersStartTls: true);
        server.ClosesAt("MAIL");
        var source = TokenSourceOf("token-1");
        var client = ClientOf(server, o => WithTokenLogin(o, certificate), tokenSource: source);
        await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Act
        await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        await source.Received(2).GetAccessTokenAsync(Arg.Any<CancellationToken>());
        Assert.Equal(2, server.Sessions.Count);
    }

    [Fact]
    public async Task SendAsync_TokenSourceThatGivesAnError_GivesCredentialsUnavailableAndTheCriticalEvent3502WithNoConnection_D440()
    {
        // Arrange
        var logger = new FakeLogger<SmtpEmailClient>();
        var client = ClientOf(Server, static o => o.UserName = "shop", logger, tokenSource: TokenSourceOf(new Failure(FailureTypes.Rejected)));

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(
            (FailureTypes.CredentialsUnavailable, 3502, LogLevel.Critical, 0),
            (result.Failure?.Type, logger.LatestRecord.Id.Id, logger.LatestRecord.Level, Server.Sessions.Count));
    }

    [Fact]
    public async Task SendAsync_TokenSourceThatThrows_GivesCredentialsUnavailableAndTheCriticalEvent3502WithNoConnection_D440()
    {
        // Arrange
        var logger = new FakeLogger<SmtpEmailClient>();
        var client = ClientOf(Server, static o => o.UserName = "shop", logger, tokenSource: TokenSourceThatThrows());

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(
            (FailureTypes.CredentialsUnavailable, 3502, LogLevel.Critical, 0),
            (result.Failure?.Type, logger.LatestRecord.Id.Id, logger.LatestRecord.Level, Server.Sessions.Count));
    }

    [Fact]
    public async Task SendAsync_TokenSourceThatThrowsAndAClassifierOfTheHost_GivesTheErrorOfTheClassifier_D141()
    {
        // Arrange
        var client = SmtpHost.ClientOf(
            SmtpTestOptions.For(Server, static o => o.UserName = "shop"), classifiers: [new SmtpConflictClassifier()], tokenSource: TokenSourceThatThrows());

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal(FailureTypes.Conflict, result.Failure?.Type);
    }

    [Fact]
    public async Task SendAsync_CancelWhileTheTokenSourceRuns_GivesOperationCancelled_D408()
    {
        // Arrange
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var source = Substitute.For<ISmtpAccessTokenSource>();
        source.GetAccessTokenAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            cancel.Cancel();
            return ValueTask.FromCanceled<FailureOr<string>>(cancel.Token);
        });
        var client = ClientOf(Server, static o => o.UserName = "shop", tokenSource: source);

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), [], cancel.Token);

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled, result.Failure?.Type);
    }

    private static void WithLogin(SmtpOptions options, System.Security.Cryptography.X509Certificates.X509Certificate2 certificate, string? userName)
    {
        options.Tls = SmtpTls.StartTls;
        options.ServerCertificateThumbprint = TestCertificates.ThumbprintOf(certificate);
        options.UserName = userName;
        options.Password = userName is null ? null : "secret";
    }

    private static void WithTokenLogin(SmtpOptions options, System.Security.Cryptography.X509Certificates.X509Certificate2 certificate)
    {
        WithLogin(options, certificate, "shop");
        options.Password = null;
    }

    private static ISmtpAccessTokenSource TokenSourceOf(FailureOr<string> accessToken)
    {
        var source = Substitute.For<ISmtpAccessTokenSource>();
        source.GetAccessTokenAsync(Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult(accessToken));
        return source;
    }

    private static ISmtpAccessTokenSource TokenSourceThatThrows()
    {
        var source = Substitute.For<ISmtpAccessTokenSource>();
        source.GetAccessTokenAsync(Arg.Any<CancellationToken>()).Returns(ValueTask.FromException<FailureOr<string>>(new HttpRequestException()));
        return source;
    }

    /// <summary>
    /// Sends three emails at the same time, so the pool opens three connections, and keeps them idle after the sends. The
    /// read timeout of 5 minutes ends no QUIT in a test, so only the limit of the dispose ends it.
    /// </summary>
    private async Task<SmtpEmailClient> AClientWithThreeIdleConnectionsAsync(TimeProvider time)
    {
        var client = ClientOf(Server, static o => (o.MaxConnections, o.Timeout) = (3, TimeSpan.FromMinutes(5)), timeProvider: time);
        FakeSmtpServer.Hold[] ends = [Server.HoldsAt(FakeSmtpServer.End), Server.HoldsAt(FakeSmtpServer.End), Server.HoldsAt(FakeSmtpServer.End)];
        Task[] sends = [.. Enumerable.Range(0, 3).Select(_ => client.SendAsync(_messageId, TestMessages.AnEmail(), [], Ct).AsTask())];
        await Task.WhenAll(ends.Select(static end => end.Reached)).WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);
        foreach (var end in ends)
        {
            end.Release();
        }

        await Task.WhenAll(sends).WaitAsync(DomainTestHost.HangGuard, TimeProvider.System, Ct);
        return client;
    }

    private static SmtpEmailClient ClientOf(
        FakeSmtpServer server,
        Action<SmtpOptions>? configure = null,
        ILogger<SmtpEmailClient>? logger = null,
        TimeProvider? timeProvider = null,
        ISmtpAccessTokenSource? tokenSource = null) =>
        SmtpHost.ClientOf(SmtpTestOptions.For(server, configure), logger, timeProvider: timeProvider, tokenSource: tokenSource);

    private static (string? Name, string Address)[] MailboxesOf(InternetAddressList list) =>
        [.. list.Mailboxes.Select(static mailbox => (string.IsNullOrEmpty(mailbox.Name) ? null : mailbox.Name, mailbox.Address))];

    private static MimeMessage EmailOf(SmtpSession session) => EmailOf(Assert.Single(session.Data));

    private static MimeMessage EmailOf(string data) => MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(data)));

    [Fact]
    public async Task SendAsync_EmailWithAnAttachment_SendsTheFileAsAnAttachmentPart_D611()
    {
        // Arrange
        EmailAttachmentContent[] files = [new("terms.pdf", "application/pdf", new MemoryStream("terms"u8.ToArray()))];

        // Act
        await Client.SendAsync(_messageId, TestMessages.AnEmail(), files, Ct);

        // Assert
        var attachment = Assert.IsType<MimePart>(Assert.Single(EmailOf(Assert.Single(Server.Sessions)).Attachments));
        using var content = new MemoryStream();
        await attachment.Content!.DecodeToAsync(content, Ct);
        Assert.Equal(("terms.pdf", "application/pdf", "terms"), (attachment.FileName, attachment.ContentType.MimeType, Encoding.UTF8.GetString(content.ToArray())));
    }
}
