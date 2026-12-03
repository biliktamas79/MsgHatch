using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Tests.Unit.Contracts;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using NSubstitute;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>
/// The email transport: the use cases of the transport contract, and the rules that only this transport has: the
/// envelope and the id that it gives to the email client, and the redirect of a test message (section 4.8).
/// </summary>
public sealed class EmailTransportUnitTests : TransportTestsBase<ITransport>, IDisposable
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
        await _client.Received(1).SendAsync(id, Arg.Is<EmailMessage>(sent => ReferenceEquals(sent, email)), Ct);
    }

    [Fact]
    public async Task SendAsync_RedirectTo_SendsToTheOneRedirectAddressWithNoCopiesAndKeepsTheReplyTo_D353()
    {
        // Arrange
        const string redirectTo = "tester@example.com";
        var email = TestMessages.AnEmail(
            to: ["client1@example.com", "Kovács Ödön <odon@example.com>"], cc: ["cc1@example.com", "cc2@example.com"],
            bcc: ["bcc1@example.com", "bcc2@example.com"], replyTo: ["support@example.com", "Help <help@example.com>"]);

        // Act
        await Transport.SendAsync(TestMessages.AnOutgoingEmail(email), redirectTo, Ct);

        // Assert
        var sent = (EmailMessage)_client.ReceivedCalls().Single().GetArguments()[1]!;
        Assert.Equal([redirectTo], sent.To);
        Assert.Equal(
            (email.Subject, email.HtmlBody, email.TextBody, (IReadOnlyList<string>?)null, (IReadOnlyList<string>?)null, email.ReplyTo),
            (sent.Subject, sent.HtmlBody, sent.TextBody, sent.Cc, sent.Bcc, sent.ReplyTo));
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
        Assert.Equal(Errors.ValidationFailed, result.Error?.Type);
        Assert.Empty(_client.ReceivedCalls());
    }

    [Fact]
    public async Task CheckHealthAsync_ErrorOfTheClient_ReturnsTheSameError()
    {
        // Arrange
        var expected = new Error(Errors.Unavailable);
        _client.CheckHealthAsync(Ct).Returns(ValueTask.FromResult<Error?>(expected));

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
