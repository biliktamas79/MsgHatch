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
    /// <returns>Null, or <see cref="Errors.ValidationFailed"/> with the message of the first rule that the draft breaks.</returns>
    /// <exception cref="ArgumentNullException">The draft is null.</exception>
    public static Error? Check(SubscriptionDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var recipients = draft.Recipients ?? SubscriptionRecipients.ScopeUsers;
        return !OwnerMatchesItsLevel(draft.Owner) ? Invalid("The owner does not match its level.")
            : HasADefaultId(draft, recipients) ? Invalid("The message type, the channel, and each named user are not the default of their id type.")
            : draft.Kind == SubscriptionKind.OptOut ? OptOutError(draft, recipients)
            : draft.Channel is null || draft.Settings is null ? Invalid("A channel subscription has a channel and settings.")
            : HasAnEmptyLanguage(draft.Settings) ? Invalid("The language of the settings is null or the name of a culture, and is not empty.")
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

    private static Error? OptOutError(SubscriptionDraft draft, SubscriptionRecipients recipients) =>
        draft.Settings is not null ? Invalid("An opt-out has no settings.")
        : recipients.Kind != RecipientKind.ScopeUsers || draft.Mandatory ? Invalid("An opt-out is for the scope users, and is not mandatory.")
        : null;

    private static Error? RecipientsError(SubscriptionDraft draft, SubscriptionRecipients recipients) =>
        draft.Owner.Level == SubscriptionLevel.User && recipients.Kind != RecipientKind.ScopeUsers
            ? Invalid("A user subscription is for the scope users.")
        : draft.Mandatory && (draft.Owner.Level == SubscriptionLevel.User || recipients.Kind != RecipientKind.ScopeUsers)
            ? Invalid("A mandatory subscription is a default or company subscription for the scope users.")
        : recipients.Kind == RecipientKind.NamedUsers && !HasOneToHundredDifferentUsers(recipients.Users)
            ? Invalid("Named users are 1 to 100 different users.")
        : recipients.Kind == RecipientKind.Addresses && draft.Settings is not IAddressListSettings { To.Count: > 0 }
            ? Invalid("A subscription for addresses has settings with address lists and at least one To address.")
        : recipients.Kind != RecipientKind.Addresses && HasAnAddress(draft.Settings as IAddressListSettings)
            ? Invalid("Only a subscription for addresses has To, Cc, or Bcc addresses.")
        : null;

    private static bool HasAnAddress(IAddressListSettings? lists) =>
        lists is { To.Count: > 0 } or { Cc.Count: > 0 } or { Bcc.Count: > 0 };

    private static bool HasOneToHundredDifferentUsers(IReadOnlyList<UserId> users) =>
        users.Count is > 0 and <= _maxNamedUsers && users.Distinct().Count() == users.Count;

    private static Error Invalid(string message) => new(Errors.ValidationFailed, message);
}
