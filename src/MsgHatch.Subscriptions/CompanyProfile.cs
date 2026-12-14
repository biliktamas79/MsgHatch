using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions;

/// <summary>The profile of a company from the recipient directory (D76).</summary>
[Equatable]
public sealed partial record CompanyProfile
{
    /// <summary>The company.</summary>
    public required CompanyId Id { get; init; }

    /// <summary>
    /// The default language of the company, or null. It is the name of a predefined culture, spelled as the culture
    /// spells it with no underscore (D576), for example <c>hu-HU</c>. Give null, not an empty name, for no language:
    /// the email composer fails the route of an empty name with <c>ValidationFailed</c>.
    /// </summary>
    public required string? DefaultLanguage { get; init; }

    /// <summary>The addresses of the company itself, for example the email address of its administrator.</summary>
    [EqualityComparer(typeof(ReadOnlyDictionaryComparer<ChannelId, string>))]
    public required IReadOnlyDictionary<ChannelId, string> Addresses { get; init; }
}
