using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Channels.Email.Tests.Unit;

public sealed class EmailChannelSettingsValidatorUnitTests
{
    private const ChannelFeatures _emailFeatures = ChannelFeatures.Languages | ChannelFeatures.RichText;

    public static TheoryData<string, ChannelSettings, ChannelFeatures, int?> SettingsRows => new()
    {
        { "defaults", new EmailChannelSettings(), _emailFeatures, null },
        { "a language", new EmailChannelSettings("hu-HU"), _emailFeatures, null },
        { "plain text with rich text", new EmailChannelSettings(Format: EmailFormat.PlainText), _emailFeatures, null },
        { "plain text with no rich text", new EmailChannelSettings(Format: EmailFormat.PlainText), ChannelFeatures.Languages, null },
        { "html with no rich text", new EmailChannelSettings(Format: EmailFormat.Html), ChannelFeatures.Languages, 400 },
        { "an unknown format", new EmailChannelSettings(Format: (EmailFormat)7), _emailFeatures, 400 },
        { "the settings of another channel", new OtherChannelSettings(), _emailFeatures, 400 },
    };

    public static TheoryData<string, EmailChannelSettings, int?> AddressRows => new()
    {
        { "a plain address", WithTo("client1@example.com"), null },
        { "a name with accents", WithTo("Ödön Űr <odon@pelda.hu>"), null },
        { "a quoted name with a comma", WithTo("\"Smith, John\" <john@acme.example>"), null },
        { "a name with a comma and no quotes", WithTo("Smith, John <john@acme.example>"), 400 },
        { "a name with a semicolon and no quotes", WithTo("Smith; John <john@acme.example>"), 400 },
        { "a quoted name with a semicolon", WithTo("\"Smith; John\" <john@acme.example>"), null },
        { "a quoted name with accents and a comma", WithTo("\"Kovács, Ödön\" <odon@pelda.hu>"), null },
        { "a name with a quote only at its start", WithTo("\"Smith, John <john@acme.example>"), 400 },
        { "a Reply-To name with a comma and no quotes", new EmailChannelSettings(ReplyTo: ["Help, Acme <help@acme.example>"]), 400 },
        { "an address in angle brackets only", WithTo("<john@acme.example>"), null },
        { "a domain with accents", WithTo("odon@példa.hu"), null },
        { "not an address", WithTo("not an address"), 400 },
        { "a text after >", WithTo("John <john@acme.example> x"), 400 },
        { "the list a@x, b@y in one text", WithTo("a@acme.example, b@acme.example"), 400 },
        { "a name with @", WithTo("john@acme <john@acme.example>"), 400 },
        { "an empty text", WithTo(""), 400 },
        { "a text of white space", WithTo("   "), 400 },
        { "a second To address that is not valid", WithTo("client1@example.com", "not an address"), 400 },
        { "an empty To list", WithTo(), null },
        { "two different To addresses", WithTo("client1@example.com", "Client 2 <client2@example.com>"), null },
        { "a duplicate with other letter case", new EmailChannelSettings(To: ["john@acme.example"], Cc: ["John <JOHN@acme.example>"]), 400 },
        { "a duplicate in Bcc", new EmailChannelSettings(To: ["john@acme.example"], Bcc: ["john@acme.example"]), 400 },
        { "a Cc address that is not valid", new EmailChannelSettings(Cc: ["not an address"]), 400 },
        { "a Bcc address that is not valid", new EmailChannelSettings(Bcc: ["not an address"]), 400 },
        { "a Reply-To address that is not valid", new EmailChannelSettings(ReplyTo: ["not an address"]), 400 },
        { "a Reply-To address that is also a To address", new EmailChannelSettings(To: ["john@acme.example"], ReplyTo: ["john@acme.example"]), null },
        { "49 addresses", WithRecipients(49), null },
        { "50 addresses", WithRecipients(50), null },
        { "51 addresses", WithRecipients(51), 400 },
    };

    public static TheoryData<string, EmailChannelSettings, string> BadAddressRows => new()
    {
        { "an empty text", WithTo("client1@example.com", ""), "Address 2 of To is empty." },
        { "not an address", new EmailChannelSettings(Cc: ["client1@example.com", "client2(at)example.com"]), "Address 2 of Cc is not an address or Name <address>." },
        { "a name with @", new EmailChannelSettings(Bcc: ["john@acme <john@acme.example>"]), "Address 1 of Bcc has an at sign in its display name." },
        { "a name with a comma and no quotes", WithTo("Smith, John <john@acme.example>"), "Address 1 of To has a comma or a semicolon in its display name with no double quotes around the name." },
        { "a duplicate", new EmailChannelSettings(To: ["john@acme.example"], Bcc: ["client1@example.com", "John <JOHN@acme.example>"]), "Address 2 of Bcc is the same as address 1 of To, with no regard to case." },
        { "a Reply-To address that is not valid", new EmailChannelSettings(ReplyTo: ["help@acme.example", "help(at)acme.example"]), "Address 2 of ReplyTo is not an address or Name <address>." },
        { "51 addresses", WithRecipients(51), "An email has 51 addresses in To, Cc, and Bcc together: 17 in To, 17 in Cc, and 17 in Bcc. The limit is 50." },
    };

    [Fact]
    public void Channel_Validator_IsForTheEmailChannel()
    {
        // Arrange
        var validator = SetupParts.SettingsValidatorOf(static builder => builder.UseEmailClient(static _ => Substitute.For<IEmailClient>()));

        // Act
        var channel = validator.Channel;

        // Assert
        Assert.Equal(EmailChannel.Id, channel);
    }

    [Theory]
    [MemberData(nameof(AddressRows))]
    public void Validate_AddressLists_GivesTheErrorCodeOfTheRule_D355(string row, EmailChannelSettings settings, int? expectedCode)
    {
        // Arrange
        var validator = SetupParts.SettingsValidatorOf(static builder => builder.UseEmailClient(static _ => Substitute.For<IEmailClient>()));

        // Act
        var error = validator.Validate(settings, _emailFeatures);

        // Assert
        Assert.Equal((row, expectedCode), (row, error?.Type.Code));
    }

    [Theory]
    [MemberData(nameof(BadAddressRows))]
    public void Validate_BadAddress_NamesItsListPositionAndRuleAndNoAddress_D355(string row, EmailChannelSettings settings, string expectedMessage)
    {
        // Arrange
        var validator = SetupParts.SettingsValidatorOf(static builder => builder.UseEmailClient(static _ => Substitute.For<IEmailClient>()));

        // Act
        var error = validator.Validate(settings, _emailFeatures);

        // Assert
        Assert.Equal((row, 400, expectedMessage, false), (row, error?.Type.Code, error?.Message, NamesAnAddressOf(settings, error?.Message)));
    }

    [Theory]
    [MemberData(nameof(SettingsRows))]
    public void Validate_Settings_GivesTheErrorCodeOfTheRule(string row, ChannelSettings settings, ChannelFeatures features, int? expectedCode)
    {
        // Arrange
        var validator = SetupParts.SettingsValidatorOf(static builder => builder.UseEmailClient(static _ => Substitute.For<IEmailClient>()));

        // Act
        var error = validator.Validate(settings, features);

        // Assert
        Assert.Equal((row, expectedCode), (row, error?.Type.Code));
    }

    private static EmailChannelSettings WithTo(params string[] to) => new(To: to);

    private static bool NamesAnAddressOf(EmailChannelSettings settings, string? message) =>
        message is not null
        && (message.Contains('@', StringComparison.Ordinal)
            || ((IEnumerable<IReadOnlyList<string>?>)[settings.To, settings.Cc, settings.Bcc, settings.ReplyTo])
                .SelectMany(static list => list ?? [])
                .Any(text => text.Length > 0 && message.Contains(text, StringComparison.Ordinal)));

    /// <summary>Settings with <paramref name="count"/> different addresses, divided between To, Cc, and Bcc.</summary>
    private static EmailChannelSettings WithRecipients(int count)
    {
        string[] addresses = [.. Enumerable.Range(1, count).Select(static number => $"client{number}@example.com")];
        return new(To: addresses[..(count / 3)], Cc: addresses[(count / 3)..(2 * count / 3)], Bcc: addresses[(2 * count / 3)..]);
    }
}
