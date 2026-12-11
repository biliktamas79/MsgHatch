using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Subscriptions.Management;

/// <summary>
/// The rules of a subscription draft that need no state (D234, rules 2.3 of <c>docs/subscription-domain.md</c>). Each
/// implementation of <see cref="ISubscriptionCommands"/> runs them before each check that needs the registry, the
/// directory, or the store, so each implementation gives the same first error for an input.
/// </summary>
public static class SubscriptionDraftRules
{
    private const int _maxNamedUsers = 100;

    /// <summary>Checks a draft with the rules that need no state.</summary>
    /// <param name="draft">The draft.</param>
    /// <returns>Null, or <see cref="FailureTypes.ValidationFailed"/> with the message of the first rule that the draft breaks.</returns>
    /// <exception cref="ArgumentNullException">The draft is null.</exception>
    public static Failure? Check(SubscriptionDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var recipients = draft.Recipients ?? SubscriptionRecipients.ScopeUsers;
        return !OwnerMatchesItsLevel(draft.Owner)
                ? Invalid($"An owner of the level {draft.Owner.Level} must have only the id of its level: no id for Default, a company id for Company, and a user id for User.")
            : HasADefaultId(draft, recipients)
                ? Invalid("The message type, the channel, and each named user must not be the default of their id type, because the default has no name (D385).")
            : draft.Kind == SubscriptionKind.OptOut ? OptOutError(draft, recipients)
            : draft.Channel is null || draft.Settings is null
                ? Invalid($"A channel subscription must have a channel and settings. It has {(draft.Channel is null ? "no channel" : "a channel")} and {(draft.Settings is null ? "no settings" : "settings")}.")
            : HasAnEmptyLanguage(draft.Settings)
                ? Invalid("The language of the settings must be null or the name of a culture. It is empty or white space. An empty language is the invariant culture, which no template has (D385).")
            : RecipientsError(draft, recipients);
    }

    /// <summary>The default of an id has no text, so a store or a resolution fails much later (B-13, D385).</summary>
    private static bool HasADefaultId(SubscriptionDraft draft, SubscriptionRecipients recipients) =>
        draft is { Type.Name: null } or { Channel.Name: null } || recipients.Users.Any(static user => user.Value is null);

    /// <summary>An empty language is the invariant culture, which no template has (C-10, D385).</summary>
    private static bool HasAnEmptyLanguage(ChannelSettings settings) =>
        settings is ILanguageSettings { Language: { } language } && string.IsNullOrWhiteSpace(language);

    private static bool OwnerMatchesItsLevel(SubscriptionOwner owner) => owner.Level switch
    {
        SubscriptionLevel.Default => owner is { Company: null, User: null },
        SubscriptionLevel.Company => owner is { Company.Value: not null, User: null },
        _ => owner is { User.Value: not null, Company: null },
    };

    private static Failure? OptOutError(SubscriptionDraft draft, SubscriptionRecipients recipients) =>
        draft.Settings is not null ? Invalid($"An opt-out must have no settings. It has settings of the type {draft.Settings.GetType().Name}.")
        : recipients.Kind != RecipientKind.ScopeUsers || draft.Mandatory
            ? Invalid($"An opt-out must have the recipients ScopeUsers and must not be mandatory. It has the recipients {recipients.Kind}, and Mandatory is {draft.Mandatory}.")
        : null;

    private static Failure? RecipientsError(SubscriptionDraft draft, SubscriptionRecipients recipients) =>
        draft.Owner.Level == SubscriptionLevel.User && recipients.Kind != RecipientKind.ScopeUsers
            ? Invalid($"A user subscription must have the recipients ScopeUsers. It has {recipients.Kind}.")
        : draft.Mandatory && (draft.Owner.Level == SubscriptionLevel.User || recipients.Kind != RecipientKind.ScopeUsers)
            ? Invalid($"A mandatory subscription must be a default or company subscription with the recipients ScopeUsers. It has the level {draft.Owner.Level} and the recipients {recipients.Kind}.")
        : recipients.Kind == RecipientKind.NamedUsers && !HasOneToHundredDifferentUsers(recipients.Users)
            ? Invalid($"The named users must be 1 to {_maxNamedUsers} different users. There are {recipients.Users.Count}, with {recipients.Users.Count - recipients.Users.Distinct().Count()} duplicates.")
        : recipients.Kind == RecipientKind.Addresses && draft.Settings is not IAddressListSettings { To.Count: > 0 }
            ? Invalid($"A subscription for addresses must have settings that implement IAddressListSettings, with at least one To address. The settings type is {draft.Settings?.GetType().Name}.")
        : recipients.Kind != RecipientKind.Addresses && HasAnAddress(draft.Settings as IAddressListSettings)
            ? Invalid($"A subscription with the recipients {recipients.Kind} must have no To, Cc, or Bcc address, because each of its users would get a copy. Only ReplyTo is allowed.")
        : null;

    private static bool HasAnAddress(IAddressListSettings? lists) =>
        lists is { To.Count: > 0 } or { Cc.Count: > 0 } or { Bcc.Count: > 0 };

    private static bool HasOneToHundredDifferentUsers(IReadOnlyList<UserId> users) =>
        users.Count is > 0 and <= _maxNamedUsers && users.Distinct().Count() == users.Count;

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);
}
