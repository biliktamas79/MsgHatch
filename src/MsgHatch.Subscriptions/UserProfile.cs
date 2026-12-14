using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions;

/// <summary>The profile of a user from the recipient directory (D76).</summary>
[Equatable]
public sealed partial record UserProfile
{
    /// <summary>The user.</summary>
    public required UserId Id { get; init; }

    /// <summary>The company of the user, or null.</summary>
    public required CompanyId? Company { get; init; }

    /// <summary>
    /// The UI language of the user, or null. It is the name of a predefined culture, spelled as the culture spells it
    /// with no underscore (D576), for example <c>hu-HU</c>. Give null, not an empty name, for no language: the email
    /// composer fails the route of an empty name with <c>ValidationFailed</c>.
    /// </summary>
    public required string? UiLanguage { get; init; }

    /// <summary>One address for each channel that needs one, for example the email address under the email channel.</summary>
    [EqualityComparer(typeof(ReadOnlyDictionaryComparer<ChannelId, string>))]
    public required IReadOnlyDictionary<ChannelId, string> Addresses { get; init; }
}
