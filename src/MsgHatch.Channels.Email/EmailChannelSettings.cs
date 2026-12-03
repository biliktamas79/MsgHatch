using System.Text.Json.Serialization;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The settings of an email route. Each address is the address only, or <c>Name &lt;address&gt;</c> (D355). Two values are
/// equal when their lists are equal in the same order, so that a subscription read back from a store is equal to the
/// stored one. The JSON has no member for a list that is null, so the JSON of settings with no lists is the JSON of
/// before the lists.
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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull), SequenceEquality] IReadOnlyList<string>? To = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull), SequenceEquality] IReadOnlyList<string>? Cc = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull), SequenceEquality] IReadOnlyList<string>? Bcc = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull), SequenceEquality] IReadOnlyList<string>? ReplyTo = null)
    : ChannelSettings, ILanguageSettings, IAddressListSettings;
