using MsgHatch.Channels.Email.DependencyInjection;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using static MsgHatch.Channels.Email.Tests.Unit.TestTypes.TestAddresses;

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
        { "an empty To list", WithTo(), null },
        { "two different To addresses", WithTo("client1@example.com", "Client 2 <client2@example.com>"), null },
        { "a duplicate with other letter case", new EmailChannelSettings(To: [An("john@acme.example")], Cc: [An("John <JOHN@acme.example>")]), 400 },
        { "a duplicate in Bcc", new EmailChannelSettings(To: [An("john@acme.example")], Bcc: [An("john@acme.example")]), 400 },
        { "a Reply-To address that is also a To address", new EmailChannelSettings(To: [An("john@acme.example")], ReplyTo: [An("john@acme.example")]), null },
        { "49 addresses", WithRecipients(49), null },
        { "50 addresses", WithRecipients(50), null },
        { "51 addresses", WithRecipients(51), 400 },
    };

    public static TheoryData<string, EmailChannelSettings, string> BadAddressRows => new()
    {
        {
            "a duplicate", new EmailChannelSettings(To: [An("john@acme.example")], Bcc: [An("client1@example.com"), An("John <JOHN@acme.example>")]),
            "Each address of To, Cc, and Bcc must be unique, with no regard to case. Address 2 of Bcc is the same as address 1 of To."
        },
        { "51 addresses", WithRecipients(51), "An email must have at most 50 addresses in To, Cc, and Bcc together. It has 51: 17 in To, 17 in Cc, and 17 in Bcc." },
    };

    public static TheoryData<string, EmailChannelSettings, string> NullItemRows => new()
    {
        { "To", new EmailChannelSettings(To: [An("client1@example.com"), null!]), "Address 2 of To must not be null." }, // a null item
        { "Cc", new EmailChannelSettings(Cc: [null!]), "Address 1 of Cc must not be null." }, // a null item
        { "Bcc", new EmailChannelSettings(Bcc: [An("client1@example.com"), null!]), "Address 2 of Bcc must not be null." }, // a null item
        { "ReplyTo", new EmailChannelSettings(ReplyTo: [An("help@acme.example"), null!]), "Address 2 of ReplyTo must not be null." }, // a null item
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
    [MemberData(nameof(NullItemRows))]
    public void Validate_NullItemOfAList_GivesValidationFailedWithItsListAndPosition_D389(string list, EmailChannelSettings settings, string expectedMessage)
    {
        // Arrange
        var validator = SetupParts.SettingsValidatorOf(static builder => builder.UseEmailClient(static _ => Substitute.For<IEmailClient>()));

        // Act
        var error = validator.Validate(settings, _emailFeatures);

        // Assert
        Assert.Equal((list, 400, expectedMessage), (list, error?.Type.Code, error?.Message));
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

    [Fact]
    public void Validate_SettingsWithOneAddress_AllocatesTheBytesOfSettingsWithNoAddress_D587()
    {
        // Arrange
        var validator = SetupParts.SettingsValidatorOf(static builder => builder.UseEmailClient(static _ => Substitute.For<IEmailClient>()));
        var noAddress = WithTo();
        var oneAddress = WithTo("client1@example.com");
        _ = (validator.Validate(noAddress, _emailFeatures), validator.Validate(oneAddress, _emailFeatures));
        var beforeNoAddress = GC.GetAllocatedBytesForCurrentThread();
        _ = validator.Validate(noAddress, _emailFeatures);
        var bytesOfNoAddress = GC.GetAllocatedBytesForCurrentThread() - beforeNoAddress;

        // Act
        var before = GC.GetAllocatedBytesForCurrentThread();
        var error = validator.Validate(oneAddress, _emailFeatures);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert
        Assert.Equal((bytesOfNoAddress, (int?)null), (allocated, error?.Type.Code));
    }

    private static EmailChannelSettings WithTo(params string[] to) => new(To: [.. to.Select(An)]);

    private static bool NamesAnAddressOf(EmailChannelSettings settings, string? message) =>
        message is not null
        && (message.Contains('@', StringComparison.Ordinal)
            || ((IEnumerable<IReadOnlyList<EmailAddress>?>)[settings.To, settings.Cc, settings.Bcc, settings.ReplyTo])
                .SelectMany(static list => list ?? [])
                .Any(address => message.Contains(address.Address, StringComparison.Ordinal)));

    /// <summary>Settings with <paramref name="count"/> different addresses, divided between To, Cc, and Bcc.</summary>
    private static EmailChannelSettings WithRecipients(int count)
    {
        EmailAddress[] addresses = [.. Enumerable.Range(1, count).Select(static number => new EmailAddress($"client{number}@example.com"))];
        return new(To: addresses[..(count / 3)], Cc: addresses[(count / 3)..(2 * count / 3)], Bcc: addresses[(2 * count / 3)..]);
    }
}
