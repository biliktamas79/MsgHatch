using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Persistence;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>The golden file of the email envelope (section 4.13), read with the content type of an email registration.</summary>
public sealed class MsgHatchJsonUnitTests
{
    [Fact]
    public async Task DeserializeOutgoing_EmailSampleOfVersion1_ReadsTheEmailEnvelope()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();

        // Act
        var message = provider.GetRequiredService<MsgHatchJson>().DeserializeOutgoing(Sample("OutgoingEmailMessage.v1.json"));

        // Assert
        var email = Assert.IsType<OutgoingMessage<EmailMessage>>(message.Value).Envelope;
        Assert.Equal(
            ("Ödön Űr rendelése: 1001", "<p>Kedves Ödön &amp; \"Űr\"</p>", "Kedves Ödön", (string?)null, (IReadOnlyList<string>?)null),
            (email.Subject, email.HtmlBody, email.TextBody, email.From, email.Bcc));
        Assert.Equal(["client1@example.com", "Ödön Űr <odon@example.com>"], email.To);
        Assert.Equal(["copy@example.com", "second@example.com"], email.Cc!);
        Assert.Equal(["\"Support, Acme\" <support@example.com>"], email.ReplyTo!);
    }

    private static byte[] Sample(string fileName)
    {
        using var stream = typeof(MsgHatchJsonUnitTests).Assembly.GetManifestResourceStream($"MsgHatch.Channels.Email.Tests.Unit.Samples.{fileName}")!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
