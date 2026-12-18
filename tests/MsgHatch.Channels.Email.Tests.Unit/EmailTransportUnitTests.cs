using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using NSubstitute;
using MsgHatch.Templates.Tests.Unit.TestTypes;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestAddresses;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>
/// The email transport: the use cases of the transport contract, and the rules that only this transport has: the
/// envelope and the id that it gives to the email client, and the redirect of a test message (section 4.8).
/// </summary>
public sealed partial class EmailTransportUnitTests : TransportTestsBase<ITransport>, IDisposable
{
    private readonly EmailTransportTestDriver _driver;

    private readonly IEmailClient _client;

    public EmailTransportUnitTests()
        : this(new EmailTransportTestDriver())
    {
    }

    private EmailTransportUnitTests(EmailTransportTestDriver driver)
        : base(driver.Transport, driver) => (_driver, _client) = (driver, driver.Client);

    public void Dispose() => _driver.Dispose();

    [Fact]
    public async Task SendAsync_OutgoingEmail_GivesTheEmailOfTheContentAndTheOutgoingMessageIdToTheClient()
    {
        // Arrange
        var (id, email) = (Guid.NewGuid(), TestMessages.AnEmail());

        // Act
        await Transport.SendAsync(TestMessages.AnOutgoingEmail(email, id), redirectTo: null, Ct);

        // Assert
        await _client.Received(1).SendAsync(id, Arg.Is<EmailMessage>(sent => ReferenceEquals(sent, email)), Arg.Any<IReadOnlyList<EmailAttachmentContent>>(), Ct);
    }

    [Fact]
    public async Task SendAsync_RedirectTo_SendsToTheOneRedirectAddressWithNoCopiesAndKeepsTheReplyTo_D353()
    {
        // Arrange
        const string redirectTo = "tester@example.com";
        var email = TestMessages.AnEmail(
            to: [An("client1@example.com"), An("Kovács Ödön <odon@example.com>")], cc: [An("cc1@example.com"), An("cc2@example.com")],
            bcc: [An("bcc1@example.com"), An("bcc2@example.com")], replyTo: [An("support@example.com"), An("Help <help@example.com>")]);

        // Act
        await Transport.SendAsync(TestMessages.AnOutgoingEmail(email), redirectTo, Ct);

        // Assert
        var sent = (EmailMessage)_client.ReceivedCalls().Single().GetArguments()[1]!;
        Assert.Equal([An(redirectTo)], sent.To);
        Assert.Equal(
            (email.Subject, email.HtmlBody, email.TextBody, (IReadOnlyList<EmailAddress>?)null, (IReadOnlyList<EmailAddress>?)null, email.ReplyTo),
            (sent.Subject, sent.HtmlBody, sent.TextBody, sent.Cc, sent.Bcc, sent.ReplyTo));
    }

    [Theory]
    [InlineData("not an address")]
    [InlineData("Tester, QA <tester@example.com>")]
    public async Task SendAsync_RedirectToThatIsNotAnEmailAddress_ReturnsValidationFailedAndCallsNoClient_D389(string redirectTo)
    {
        // Arrange
        var message = TestMessages.AnOutgoingEmail();

        // Act
        var result = await Transport.SendAsync(message, redirectTo, Ct); // a redirect address that breaks a rule of D355

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, result.Failure?.Type);
        Assert.Empty(_client.ReceivedCalls());
    }

    [Fact]
    public async Task SendAsync_ContentThatIsNotAnEmail_ReturnsValidationFailedAndCallsNoClient()
    {
        // Arrange
        var message = new OutgoingMessage<string>(
            1, TestMessages.AnOutgoingEmail().Delivery, Guid.NewGuid(), Tenant: null, new MessageType("TestEvent"), EmailChannel.Id,
            new DeliveryTarget(DeliveryTargetKind.User, "u1"), "Email:OrderEmail", 1, MessageFlags.None, TraceParent: null, Trace: null,
            "not an email");

        // Act
        var result = await Transport.SendAsync(message, redirectTo: null, Ct);

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, result.Failure?.Type);
        Assert.Empty(_client.ReceivedCalls());
    }

    [Fact]
    public async Task CheckHealthAsync_ErrorOfTheClient_ReturnsTheSameError()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        _client.CheckHealthAsync(Ct).Returns(ValueTask.FromResult<Failure?>(expected));

        // Act
        var error = await Transport.CheckHealthAsync(Ct);

        // Assert
        Assert.Same(expected, error);
    }

    [Fact]
    public void Channel_EmailTransport_IsTheEmailChannel()
    {
        // Act
        var channel = Transport.Channel;

        // Assert
        Assert.Equal(EmailChannel.Id, channel);
    }
}
