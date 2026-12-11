using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions;

/// <summary>The profile of a company from the recipient directory (D76).</summary>
[Equatable]
public sealed partial record CompanyProfile
{
    /// <summary>The company.</summary>
    public required CompanyId Id { get; init; }

    /// <summary>The default language of the company, or null.</summary>
    public required string? DefaultLanguage { get; init; }

    /// <summary>The addresses of the company itself, for example the email address of its administrator.</summary>
    [EqualityComparer(typeof(ReadOnlyDictionaryComparer<ChannelId, string>))]
    public required IReadOnlyDictionary<ChannelId, string> Addresses { get; init; }
}
