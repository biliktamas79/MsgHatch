using System.Text.Json.Serialization;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The settings of an email route. Each address is an <see cref="EmailAddress"/> (D355, D389), and the JSON of an address is
/// its text. Two values are equal when their lists are equal in the same order, so that a subscription read back from a
/// store is equal to the stored one. The JSON has no member for a list that is null, so the JSON of settings with no
/// lists is the JSON of before the lists. A router and the subscription manager read the text of each address through
/// <see cref="IAddressListSettings"/>.
/// </summary>
/// <param name="Language">
/// The language, or null for the UI language of the user, or the default language of the company for a company target.
/// </param>
/// <param name="Format">The format of the email.</param>
/// <param name="To">
/// The fixed recipient addresses (D351), after the address of the route, or null. A subscription for addresses has at
/// least one, and a subscription for other recipients has none.
/// </param>
/// <param name="Cc">The fixed copy addresses, or null.</param>
/// <param name="Bcc">The fixed blind copy addresses, or null.</param>
/// <param name="ReplyTo">The addresses of a reply, or null for the Reply-To of the sender options (D354).</param>
[Equatable]
public sealed partial record EmailChannelSettings(
    string? Language = null,
    EmailFormat Format = EmailFormat.Html,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull), SequenceEquality] IReadOnlyList<EmailAddress>? To = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull), SequenceEquality] IReadOnlyList<EmailAddress>? Cc = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull), SequenceEquality] IReadOnlyList<EmailAddress>? Bcc = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull), SequenceEquality] IReadOnlyList<EmailAddress>? ReplyTo = null)
    : ChannelSettings, ILanguageSettings, IAddressListSettings
{
    /// <inheritdoc />
    IReadOnlyList<string>? IAddressListSettings.To => TextsOf(To);

    /// <inheritdoc />
    IReadOnlyList<string>? IAddressListSettings.Cc => TextsOf(Cc);

    /// <inheritdoc />
    IReadOnlyList<string>? IAddressListSettings.Bcc => TextsOf(Bcc);

    private static string[]? TextsOf(IReadOnlyList<EmailAddress>? addresses) =>
        addresses is null ? null : [.. addresses.Select(static address => address?.ToString() ?? string.Empty)];
}
