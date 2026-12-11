using System.Text.Json;
using System.Text.Json.Serialization;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email;

/// <summary>
/// An email address with an optional display name (D389). Its text is the address only, or <c>Name &lt;address&gt;</c>
/// with the name in double quotes when it has one of the characters <c>,;&lt;&gt;()[]:</c>. The JSON of a value is that
/// text. Two values are equal when their addresses and names are equal with case.
/// </summary>
/// <param name="Address">
/// The address, for example <c>ann@example.com</c>. A pair of an address and a name that is not an address of D355 and
/// D389, or that its text does not keep, throws <see cref="ArgumentException"/>. <see cref="Create"/> gives an error instead.
/// </param>
/// <param name="Name">The display name, or null for none. It has no <c>@</c>, <c>"</c>, or <c>\</c>, and no space at its start or end.</param>
[JsonConverter(typeof(EmailAddressJsonConverter))]
public sealed record EmailAddress(string Address, string? Name = null)
{
    /// <summary>The address.</summary>
    public string Address { get; } = EmailAddresses.KeepsItsText(Address, Name)
        ? Address
        : throw new ArgumentException(
            "Address and Name must form an email address of D355 and D389 whose text reads back as the same address and name. EmailAddress.Create gives the rule that a text breaks.",
            nameof(Address));

    /// <summary>The display name, or null for none.</summary>
    public string? Name { get; } = Name;

    /// <summary>Checks a text from outside, for example from the configuration or a directory (D355, D389).</summary>
    /// <param name="text">The address only, or <c>Name &lt;address&gt;</c>.</param>
    /// <returns>The address, or <see cref="FailureTypes.ValidationFailed"/> with the broken rule, but never the text.</returns>
    public static FailureOr<EmailAddress> Create(string? text) =>
        EmailAddresses.ProblemOf(text, out var address, out var name) is { } problem
            ? new Failure(FailureTypes.ValidationFailed, $"The email address {problem}.")
            : new EmailAddress(address, name);

    /// <summary>Gives the address only, or <c>Name &lt;address&gt;</c>.</summary>
    public override string ToString() => EmailAddresses.TextOf(Address, Name);
}

/// <summary>
/// The JSON of an <see cref="EmailAddress"/>: its text (D389). A text that is not an address throws <see cref="JsonException"/>.
/// It is public, so that a source-generated JSON context of a host can use it.
/// </summary>
public sealed class EmailAddressJsonConverter : JsonConverter<EmailAddress>
{
    /// <inheritdoc />
    public override EmailAddress Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var address = EmailAddress.Create(
            reader.TokenType == JsonTokenType.String
                ? reader.GetString()
                : throw new JsonException($"An email address must be a JSON string. Its JSON token is {reader.TokenType}."));
        return address.IsFailure ? throw new JsonException(address.Failure.Message) : address.Value;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, EmailAddress value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}
