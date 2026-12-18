using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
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
            ("Ödön Űr rendelése: 1001", "<p>Kedves Ödön &amp; \"Űr\"</p>", "Kedves Ödön", (EmailAddress?)null, (IReadOnlyList<EmailAddress>?)null),
            (email.Subject, email.HtmlBody, email.TextBody, email.From, email.Bcc));
        Assert.Equal([new EmailAddress("client1@example.com"), new EmailAddress("odon@example.com", "Ödön Űr")], email.To);
        Assert.Equal([new EmailAddress("copy@example.com"), new EmailAddress("second@example.com")], email.Cc!);
        Assert.Equal([new EmailAddress("support@example.com", "Support, Acme")], email.ReplyTo!);
    }

    [Fact]
    public async Task Serialize_EmailSampleOfVersion1_WritesTheAddressTextsOfTheSample_D389()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail")));
        await using var provider = services.Build();
        var json = provider.GetRequiredService<MsgHatchJson>();
        var sample = Sample("OutgoingEmailMessage.v1.json");
        var message = json.DeserializeOutgoing(sample).Value;

        // Act
        var written = json.Serialize(message);

        // Assert
        Assert.Equal(AddressTextsOf(sample), AddressTextsOf(written.Value));
    }

    [Fact]
    public async Task Serialize_EmailMessageOfTheGoldenSample_GivesTheSameJson()
    {
        // Arrange
        await using var provider = AnEmailRegistration();
        var json = provider.GetRequiredService<MsgHatchJson>();
        var sample = Sample("OutgoingEmailMessage.v1.json");
        var message = json.DeserializeOutgoing(sample).Value;

        // Act
        var written = json.Serialize(message);

        // Assert
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(sample)!["envelope"], JsonNode.Parse(written.Value)!["envelope"]));
    }

    [Fact]
    public async Task Serialize_EmailMessageWithAFile_WritesItsNameAsFileNameInTheListAttachmentsOfTheEnvelope_D617()
    {
        // Arrange
        await using var provider = AnEmailRegistration();
        var json = provider.GetRequiredService<MsgHatchJson>();
        var sample = Assert.IsType<OutgoingMessage<EmailMessage>>(json.DeserializeOutgoing(Sample("OutgoingEmailMessage.v1.json")).Value);
        var file = new EmailAttachment { FileName = "terms.pdf", ContentType = "application/pdf", Length = 5, Key = "k1" };
        var message = sample with { Envelope = sample.Envelope with { Attachments = [file] } };

        // Act
        var written = json.Serialize(message);

        // Assert
        Assert.Equal("terms.pdf", JsonNode.Parse(written.Value)!["envelope"]?["attachments"]?[0]?["fileName"]?.GetValue<string>());
    }

    [Fact]
    public async Task Deserialize_EmailMessageWithNoTo_GivesSerializationFailed()
    {
        // Arrange
        await using var provider = AnEmailRegistration();
        var json = provider.GetRequiredService<MsgHatchJson>();
        var sample = JsonNode.Parse(Sample("OutgoingEmailMessage.v1.json"))!.AsObject();
        sample["envelope"]!.AsObject().Remove("to");

        // Act
        var message = json.DeserializeOutgoing(JsonSerializer.SerializeToUtf8Bytes(sample));

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, message.Failure?.Type);
    }

    [Fact]
    public async Task Deserialize_EmailMessageWithNoHtmlBody_GivesSerializationFailed()
    {
        // Arrange
        await using var provider = AnEmailRegistration();
        var json = provider.GetRequiredService<MsgHatchJson>();
        var sample = JsonNode.Parse(Sample("OutgoingEmailMessage.v1.json"))!.AsObject();
        sample["envelope"]!.AsObject().Remove("htmlBody");

        // Act
        var message = json.DeserializeOutgoing(JsonSerializer.SerializeToUtf8Bytes(sample));

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, message.Failure?.Type);
    }

    private static ServiceProvider AnEmailRegistration()
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddTestEvent(static m => m.WithPayload<OrderEmail, TestOrderLoader>(static p => p.AsEmail("OrderEmail")));
        return services.Build();
    }

    private static string AddressTextsOf(byte[] utf8Json)
    {
        using var document = JsonDocument.Parse(utf8Json);
        var envelope = document.RootElement.GetProperty("envelope");
        return string.Join(" / ", ((string[])["to", "from", "cc", "bcc", "replyTo"]).Select(name => $"{name}: {TextsOf(envelope.GetProperty(name))}"));
    }

    private static string TextsOf(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Array => string.Join(" | ", element.EnumerateArray().Select(static item => item.GetString())),
        _ => element.ToString(),
    };

    private static byte[] Sample(string fileName)
    {
        using var stream = typeof(MsgHatchJsonUnitTests).Assembly.GetManifestResourceStream($"MsgHatch.Channels.Email.Tests.Unit.Samples.{fileName}")!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
