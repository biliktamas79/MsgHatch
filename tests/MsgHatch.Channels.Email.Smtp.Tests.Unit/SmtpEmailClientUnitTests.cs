using System.Text;
using Microsoft.Extensions.Options;
using MimeKit;
using MsgHatch.Channels.Email.Smtp.Tests.Unit.TestTypes;
using MsgHatch.Channels.Email.Tests.Unit.Contracts;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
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
        await Client.SendAsync(_messageId, email, Ct);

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
        await Client.SendAsync(_messageId, email, Ct);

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
        await Client.SendAsync(_messageId, email, Ct);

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
        await Client.SendAsync(_messageId, email, Ct);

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
        await Client.SendAsync(_messageId, email, Ct);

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
        await Client.SendAsync(_messageId, email, Ct);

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
        await Client.SendAsync(_messageId, email, Ct);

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
        var result = await Client.SendAsync(_messageId, TestMessages.AnEmail(), Ct);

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
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), Ct);

        // Assert
        var session = Assert.Single(server.Sessions);
        Assert.Equal((false, true, 1), (result.IsError, session.Tls, session.Data.Count));
    }

    [Fact]
    public async Task SendAsync_ImplicitTlsWithTheThumbprintOfTheCertificate_SendsTheEmailOverTls_D405()
    {
        // Arrange
        using var certificate = TestCertificates.ASelfSignedServerCertificate();
        await using var server = new FakeSmtpServer(certificate, implicitTls: true, offersAuth: false);
        var client = ClientOf(server, o => { o.Tls = SmtpTls.Implicit; o.ServerCertificateThumbprint = TestCertificates.ThumbprintOf(certificate); });

        // Act
        var result = await client.SendAsync(_messageId, TestMessages.AnEmail(), Ct);

        // Assert
        var session = Assert.Single(server.Sessions);
        Assert.Equal((false, true, 1), (result.IsError, session.Tls, session.Data.Count));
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
        await client.SendAsync(_messageId, TestMessages.AnEmail(), Ct);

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
        await client.SendAsync(_messageId, TestMessages.AnEmail(), Ct);

        // Assert
        var session = Assert.Single(server.Sessions);
        Assert.Equal((0, 1), (session.Commands.Count(static command => command.StartsWith("AUTH", StringComparison.Ordinal)), session.Data.Count));
    }

    private static SmtpEmailClient ClientOf(FakeSmtpServer server, Action<SmtpOptions>? configure = null) =>
        new(Options.Create(SmtpTestOptions.For(server, configure)));

    private static (string? Name, string Address)[] MailboxesOf(InternetAddressList list) =>
        [.. list.Mailboxes.Select(static mailbox => (string.IsNullOrEmpty(mailbox.Name) ? null : mailbox.Name, mailbox.Address))];

    private static MimeMessage EmailOf(SmtpSession session) => EmailOf(Assert.Single(session.Data));

    private static MimeMessage EmailOf(string data) => MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(data)));
}
