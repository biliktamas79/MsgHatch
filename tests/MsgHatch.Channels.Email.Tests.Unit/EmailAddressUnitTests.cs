using System.Net.Mail;
using System.Text.Json;
using MsgHatch.Channels.Email.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Email.Tests.Unit;

/// <summary>The typed email address (D389), with the rules of D355.</summary>
public sealed class EmailAddressUnitTests
{
    public static TheoryData<string, string?, int?> CreateRows => new()
    {
        { "a plain address", "client1@example.com", null },
        { "a name with accents", "Ödön Űr <odon@pelda.hu>", null },
        { "a quoted name with a comma", "\"Smith, John\" <john@acme.example>", null },
        { "a name with a comma and no quotes", "Smith, John <john@acme.example>", 400 },
        { "a name with a semicolon and no quotes", "Smith; John <john@acme.example>", 400 },
        { "a quoted name with a semicolon", "\"Smith; John\" <john@acme.example>", null },
        { "a quoted name with accents and a comma", "\"Kovács, Ödön\" <odon@pelda.hu>", null },
        { "a name with a quote only at its start", "\"Smith, John <john@acme.example>", 400 },
        { "an address in angle brackets only", "<john@acme.example>", null },
        { "a domain with accents", "odon@példa.hu", null },
        { "not an address", "not an address", 400 },
        { "a text after >", "John <john@acme.example> x", 400 },
        { "the list a@x, b@y in one text", "a@acme.example, b@acme.example", 400 },
        { "a name with @", "john@acme <john@acme.example>", 400 },
        { "an empty text", "", 400 },
        { "a text of white space", "   ", 400 },
        { "null", null, 400 },
        { "a name with an escaped double quote", "\"Ann \\\"Ops\\\"\" <ann@example.com>", 400 },
        { "a name with a backslash", "Ann\\Ops <ann@example.com>", 400 },
    };

    public static TheoryData<string, string, string> BadTextRows => new()
    {
        { "an empty text", "", "The email address must not be empty." },
        { "not an address", "client2(at)example.com", "The email address must be an address or Name <address>." },
        { "a name with @", "john@acme <john@acme.example>", "The email address must have no at sign in its display name." },
        {
            "a name with an escaped double quote", "\"Ann \\\"Ops\\\"\" <ann@example.com>",
            "The email address must have no double quote and no backslash in its display name."
        },
        { "a name with a backslash", "Ann\\Ops <ann@example.com>", "The email address must have no double quote and no backslash in its display name." },
        {
            "a name with a comma and no quotes", "Smith, John <john@acme.example>",
            "The email address must have double quotes around a display name with a comma or a semicolon."
        },
    };

    public static TheoryData<string, string, string, string?> PartRows => new()
    {
        { "an address only", "client1@example.com", "client1@example.com", null },
        { "a name with accents", "Ödön Űr <odon@pelda.hu>", "odon@pelda.hu", "Ödön Űr" },
        { "a quoted name with a comma", "\"Smith, John\" <john@acme.example>", "john@acme.example", "Smith, John" },
        { "an address in angle brackets only", "<john@acme.example>", "john@acme.example", null },
        { "a quoted name with spaces at its ends", "\" Ann \" <ann@example.com>", "ann@example.com", "Ann" },
        { "an address with capitals", "Ann@Example.COM", "Ann@Example.COM", null },
    };

    public static TheoryData<string, string, string?, string> TextRows => new()
    {
        { "an address only", "ann@example.com", null, "ann@example.com" },
        { "a plain name", "ann@example.com", "Ann Lee", "Ann Lee <ann@example.com>" },
        { "a name with accents", "odon@pelda.hu", "Ödön Űr", "Ödön Űr <odon@pelda.hu>" },
        { ",", "a@example.com", "A,B", "\"A,B\" <a@example.com>" },
        { ";", "a@example.com", "A;B", "\"A;B\" <a@example.com>" },
        { "<", "a@example.com", "A<B", "\"A<B\" <a@example.com>" },
        { ">", "a@example.com", "A>B", "\"A>B\" <a@example.com>" },
        { "(", "a@example.com", "A(B", "\"A(B\" <a@example.com>" },
        { ")", "a@example.com", "A)B", "\"A)B\" <a@example.com>" },
        { "[", "a@example.com", "A[B", "\"A[B\" <a@example.com>" },
        { "]", "a@example.com", "A]B", "\"A]B\" <a@example.com>" },
        { ":", "a@example.com", "A:B", "\"A:B\" <a@example.com>" },
    };

    public static TheoryData<string, string, string?> BadPartRows => new()
    {
        { "an address with a space at its start", " ann@example.com", null },
        { "a text with a name as the address", "Ann <ann@example.com>", null },
        { "not an address", "not an address", null },
        { "a null address", null!, null },
        { "an empty name", "ann@example.com", "" },
        { "a name with a space at its end", "ann@example.com", "Ann " },
        { "a name with a double quote", "ann@example.com", "Ann \"Ops\"" },
        { "a name with a backslash", "ann@example.com", "Ann\\Ops" },
        { "a name with @", "ann@example.com", "ann@example.com" },
    };

    public static TheoryData<string, string> BadJsonRows => new()
    {
        { "a text that is not an address", "\"not an address\"" },
        { "an empty text", "\"\"" },
        { "a number", "42" },
    };

    [Theory]
    [MemberData(nameof(CreateRows))]
    public void Create_Text_GivesTheErrorCodeOfTheRule_D355(string row, string? text, int? expectedCode)
    {
        // Act
        var address = EmailAddress.Create(text);

        // Assert
        Assert.Equal((row, expectedCode), (row, address.Failure?.Type.Code));
    }

    [Theory]
    [MemberData(nameof(BadTextRows))]
    public void Create_BadText_NamesTheRuleAndNoAddress_D389(string row, string text, string expectedMessage)
    {
        // Act
        var address = EmailAddress.Create(text);

        // Assert
        Assert.Equal((row, 400, expectedMessage), (row, address.Failure?.Type.Code, address.Failure?.Message));
    }

    [Theory]
    [MemberData(nameof(PartRows))]
    public void Create_ValidText_GivesItsAddressAndItsName_D389(string row, string text, string expectedAddress, string? expectedName)
    {
        // Act
        var address = EmailAddress.Create(text);

        // Assert
        Assert.Equal((row, expectedAddress, expectedName), (row, address.Value.Address, address.Value.Name));
    }

    [Theory]
    [MemberData(nameof(TextRows))]
    public void ToString_AddressAndName_GivesTheTextThatCreateReadsBack_D389(string row, string address, string? name, string expectedText)
    {
        // Arrange
        var value = new EmailAddress(address, name);

        // Act
        var text = value.ToString();

        // Assert
        Assert.Equal((row, expectedText, value), (row, text, EmailAddress.Create(text).Value));
    }

    [Theory]
    [MemberData(nameof(BadPartRows))]
    public void Constructor_PairThatIsNotAnAddressOfItsText_ThrowsArgumentException_D389(string row, string address, string? name)
    {
        // Act
        var exception = Record.Exception(() => new EmailAddress(address, name));

        // Assert
        Assert.Equal((row, typeof(ArgumentException)), (row, exception?.GetType()));
    }

    [Fact]
    public void Equals_AddressesThatDifferOnlyInLetterCase_AreNotEqual_D389()
    {
        // Arrange
        var address = new EmailAddress("ann@example.com", "Ann");

        // Act
        var (same, otherCase) = (address.Equals(new EmailAddress("ann@example.com", "Ann")), address.Equals(new EmailAddress("Ann@example.com", "Ann")));

        // Assert
        Assert.Equal((true, false), (same, otherCase));
    }

    [Fact]
    public void Serialize_AddressInAJsonContextOfAHost_WritesItsTextAndReadsItBack_D389()
    {
        // Arrange
        var address = new EmailAddress("john@acme.example", "Smith, John");

        // Act
        var json = JsonSerializer.Serialize(address, TestJsonContext.Default.EmailAddress);

        // Assert
        Assert.Equal(
            ("\"Smith, John\" <john@acme.example>", address),
            (JsonSerializer.Deserialize(json, TestJsonContext.Default.String), JsonSerializer.Deserialize(json, TestJsonContext.Default.EmailAddress)));
    }

    [Theory]
    [MemberData(nameof(BadJsonRows))]
    public void Deserialize_JsonThatIsNotTheTextOfAnAddress_ThrowsJsonException_D389(string row, string json)
    {
        // Act
        var exception = Record.Exception(() => JsonSerializer.Deserialize(json, TestJsonContext.Default.EmailAddress));

        // Assert
        Assert.Equal((row, typeof(JsonException)), (row, exception?.GetType()));
    }

    [Fact]
    public void Create_TextThatIsOnlyTheAddress_ReadsTheTextTwoTimes_D587()
    {
        // Arrange
        const string text = "client1@example.com";
        _ = EmailAddress.Create(text);
        var beforeRead = GC.GetAllocatedBytesForCurrentThread();
        MailAddress.TryCreate(text, out var read);
        _ = read!.Address;
        var oneRead = GC.GetAllocatedBytesForCurrentThread() - beforeRead;

        // Act
        var before = GC.GetAllocatedBytesForCurrentThread();
        var address = EmailAddress.Create(text);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Assert
        Assert.Equal((2L, text, (string?)null), (allocated / oneRead, address.Value.Address, address.Value.Name));
    }
}
