using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.Email.Smtp.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using DomainTestHost = MsgHatch.Tests.Unit.TestTypes.TestHost;
using MsgHatch.Channels.Email.Smtp.Tests.Integration.TestTypes;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestAddresses;

namespace MsgHatch.Channels.Email.Smtp.Tests.Integration;

/// <summary>
/// The SMTP client against Mailpit (D410): the email and the receipt on a plain Mailpit, TLS and the login on Mailpits
/// with a test certificate, and the error replies of Chaos. The tests of one class run one after the other, so a test of
/// Chaos sets its triggers with no effect on another test.
/// </summary>
public sealed class SmtpEmailClientIntegTests(PlainMailpit plain, StartTlsMailpit startTls, ImplicitTlsMailpit implicitTls, ChaosMailpit chaos)
    : IClassFixture<PlainMailpit>, IClassFixture<StartTlsMailpit>, IClassFixture<ImplicitTlsMailpit>, IClassFixture<ChaosMailpit>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, string, int, int> ChaosRows => new()
    {
        { "Recipient:550:100", "Recipient", 550, 403 },
        { "Sender:451:100", "Sender", 451, 503 },
        { "Authentication:535:100", "Authentication", 535, 401 },
    };

    public static TheoryData<string> MailpitRows => ["plain", "STARTTLS with a login", "implicit TLS", "Chaos with no trigger"];

    [Fact]
    public async Task SendAsync_EmailWithAccentedLetters_ArrivesWithTheSameValuesAndGivesTheReplyOfMailpit_D409()
    {
        // Arrange
        await using var client = ClientOf(OptionsFor(plain));
        var id = Guid.NewGuid();
        var email = new EmailMessage
        {
            To = [An("Zoë Ábel <zoe@example.com>")],
            Subject = "Árvíztűrő tükörfúrógép",
            HtmlBody = "<p>Ödön Űr</p>",
            TextBody = "Ödön Űr",
        };

        // Act
        var result = await client.SendAsync(id, email, [], Ct);

        // Assert
        var message = await plain.MessageAsync(MessageIdOf(id), Ct);
        Assert.Equal(
            ("Árvíztűrő tükörfúrógép", "Ödön Űr", "<p>Ödön Űr</p>", "Zoë Ábel", "Példa Bolt"),
            (message.Subject, message.Text, message.Html, Assert.Single(message.To).Name, message.From.Name));
        Assert.Equal((message.Id, $"2.0.0 Ok: queued as {message.Id}"), (result.Value.ProviderMessageId, result.Value.ProviderResponse));
    }

    [Fact]
    public async Task SendAsync_EmailWithAnAttachment_ArrivesWithTheFileNameTheContentTypeAndTheBytes_D611()
    {
        // Arrange
        await using var client = ClientOf(OptionsFor(plain));
        var id = Guid.NewGuid();
        var bytes = "%PDF-1.7 Ödön"u8.ToArray();
        var email = new EmailMessage { To = [An("zoe@example.com")], Subject = "Számla", HtmlBody = "<p>Számla</p>", TextBody = "Számla" };
        EmailAttachmentContent[] files = [new("számla 2030.pdf", "application/pdf", new MemoryStream(bytes))];

        // Act
        await client.SendAsync(id, email, files, Ct);

        // Assert
        var message = await plain.MessageAsync(MessageIdOf(id), Ct);
        var attachment = Assert.Single(message.Attachments);
        Assert.Equal(
            ("számla 2030.pdf", "application/pdf", Convert.ToHexString(bytes)),
            (attachment.FileName, attachment.ContentType, Convert.ToHexString(await plain.PartAsync(message.Id, attachment.PartID, Ct))));
    }

    /// <summary>
    /// Mailpit v1.34.1 writes each recipient of the envelope that no To or Cc header has into a Bcc header of its stored
    /// copy, so this test cannot see a Bcc header of the client. The unit test on <c>FakeSmtpServer</c> checks the data.
    /// </summary>
    [Fact]
    public async Task SendAsync_ToCcAndBcc_ArriveAsTheirRecipientsWithTheMessageIdOfD409()
    {
        // Arrange
        await using var client = ClientOf(OptionsFor(plain));
        var id = Guid.NewGuid();
        var email = TestMessages.AnEmail(to: [An("ann@example.com")], cc: [An("bob@example.com")], bcc: [An("cid@example.com")]);

        // Act
        await client.SendAsync(id, email, [], Ct);

        // Assert
        var message = await plain.MessageAsync(MessageIdOf(id), Ct);
        Assert.Equal(
            (MessageIdOf(id), "ann@example.com", "bob@example.com", "cid@example.com"),
            (message.MessageId, Assert.Single(message.To).Address, Assert.Single(message.Cc).Address, Assert.Single(message.Bcc).Address));
    }

    [Fact]
    public async Task SendAsync_StartTlsWithALogin_ArrivesOnAMailpitWithATestCertificateAndItsThumbprint_D404()
    {
        // Arrange
        await using var client = ClientOf(OptionsFor(startTls, SmtpTls.StartTls, userName: "shop"));
        var id = Guid.NewGuid();

        // Act
        var result = await client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        var message = await startTls.MessageAsync(MessageIdOf(id), Ct);
        Assert.Equal((false, "shop"), (result.IsFailure, message.Username));
    }

    [Fact]
    public async Task SendAsync_ImplicitTls_ArrivesOnAMailpitThatRequiresTls_D404()
    {
        // Arrange
        await using var client = ClientOf(OptionsFor(implicitTls, SmtpTls.Implicit));
        var id = Guid.NewGuid();

        // Act
        var result = await client.SendAsync(id, TestMessages.AnEmail(), [], Ct);

        // Assert
        var message = await implicitTls.MessageAsync(MessageIdOf(id), Ct);
        Assert.Equal((false, MessageIdOf(id)), (result.IsFailure, message.MessageId));
    }

    [Theory]
    [MemberData(nameof(ChaosRows))]
    public async Task SendAsync_ChaosTrigger_GivesTheErrorOfTheReply_D407(string row, string trigger, int errorCode, int expectedCode)
    {
        // Arrange
        await chaos.SetChaosAsync(new() { [trigger] = new MailpitTrigger(errorCode, Probability: 100) }, Ct);
        await using var client = ClientOf(OptionsFor(chaos, SmtpTls.StartTls, userName: "shop"));

        // Act
        var result = await client.SendAsync(Guid.NewGuid(), TestMessages.AnEmail(), [], Ct);

        // Assert
        Assert.Equal((row, expectedCode), (row, result.Failure?.Type.Code));
    }

    [Fact]
    public async Task CheckHealthAsync_ChaosTriggerAtTheLogin_GivesUnauthenticated_D440()
    {
        // Arrange
        await chaos.SetChaosAsync(new() { ["Authentication"] = new MailpitTrigger(535, Probability: 100) }, Ct);
        await using var client = ClientOf(OptionsFor(chaos, SmtpTls.StartTls, userName: "shop"));

        // Act
        var error = await client.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unauthenticated, error?.Type);
    }

    [Theory]
    [MemberData(nameof(MailpitRows))]
    public async Task CheckHealthAsync_MailpitWithNoChaosTrigger_GivesNull_D407(string mailpit)
    {
        // Arrange
        await chaos.SetChaosAsync([], Ct);
        await using var client = ClientOf(OptionsOf(mailpit));

        // Act
        var error = await client.CheckHealthAsync(Ct);

        // Assert
        Assert.Equal((mailpit, (Failure?)null), (mailpit, error));
    }

    private static string MessageIdOf(Guid id) => $"{id:D}@example.com";

    private static SmtpEmailClient ClientOf(SmtpOptions options)
    {
        var services = DomainTestHost.CreateServices();
        services.AddMsgHatch().UseSmtp();
        services.AddSingleton(Options.Create(options));
        services.AddSingleton(TimeProvider.System);
        return DomainTestHost.Build(services).GetRequiredService<SmtpEmailClient>();
    }

    private static SmtpOptions OptionsFor(Mailpit mailpit, SmtpTls tls = SmtpTls.None, string? userName = null) => new()
    {
        Host = mailpit.Host,
        Port = mailpit.SmtpPort,
        Tls = tls,
        ServerCertificateThumbprint = mailpit.Certificate?.Thumbprint,
        UserName = userName,
        Password = userName is null ? null : "secret",
        SenderEmail = "noreply@example.com",
        SenderName = "Példa Bolt",
        Timeout = TimeSpan.FromSeconds(10),
    };

    private SmtpOptions OptionsOf(string mailpit) => mailpit switch
    {
        "plain" => OptionsFor(plain),
        "STARTTLS with a login" => OptionsFor(startTls, SmtpTls.StartTls, userName: "shop"),
        "implicit TLS" => OptionsFor(implicitTls, SmtpTls.Implicit),
        _ => OptionsFor(chaos, SmtpTls.StartTls, userName: "shop"),
    };
}
