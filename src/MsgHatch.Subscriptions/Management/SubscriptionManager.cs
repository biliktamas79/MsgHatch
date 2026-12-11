using System.Globalization;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.Resolution;

namespace MsgHatch.Subscriptions.Management;

/// <summary>
/// The subscription management API on <see cref="ISubscriptionStore"/> (D53, D78, section 4.17). A create or an update
/// runs the rules of <see cref="SubscriptionDraftRules"/> first, then the checks that need the registry and the directory,
/// and checks the conflicts only for a valid draft, so an invalid draft never gives <see cref="FailureTypes.Conflict"/> (D234).
/// </summary>
internal sealed class SubscriptionManager(
    ISubscriptionStore store,
    IRecipientDirectory directory,
    IMessageRegistry registry,
    IEnumerable<IChannelSettingsValidator> validators,
    IEnumerable<ISubscriptionMessage> scopedMessages,
    TimeProvider time,
    IOptions<MsgHatchOptions> options)
    : ISubscriptionQueries, ISubscriptionCommands
{
    private readonly HashSet<Type> _scopedEventTypes =
        [.. scopedMessages.Where(static message => message.HasScope).Select(static message => message.EventType)];

    public ValueTask<FailureOr<IReadOnlyList<ChannelDescriptor>>> GetChannelsAsync(CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelDescriptor>>.ForValue(registry.Channels));

    public async ValueTask<FailureOr<IReadOnlyList<MessageTypeState>>> GetMessageTypesAsync(MessageTypeQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        UserProfile? user = null;
        if (query.User is { } userId)
        {
            var profile = await ProfileOfAsync(userId, ct);
            if (profile.IsFailure || profile.Value is null)
            {
                return profile.Failure ?? new Failure(FailureTypes.NotFound, "The recipient directory has no profile for the user of the query.");
            }

            user = profile.Value;
        }

        var states = new List<MessageTypeState>();
        foreach (var type in RoutedMessageTypes(query.Type))
        {
            var company = user is null ? query.Company : user.Company;
            var subscriptions = await FindBelowTheCacheAsync(
                type.Type, company is { } c ? [c] : [], user is null ? [] : [user.Id], ct);
            if (subscriptions.IsFailure)
            {
                return subscriptions.Failure;
            }

            states.Add(new MessageTypeState(type.Type, type.Channels, Applied(type.Type, subscriptions.Value, user, company)));
        }

        return states;
    }

    public ValueTask<FailureOr<SubscriptionPage>> GetSubscriptionsAsync(SubscriptionQuery query, CancellationToken ct) =>
        SubscriptionQueryRules.Check(query) is { } invalid ? ValueTask.FromResult<FailureOr<SubscriptionPage>>(invalid) : store.QueryAsync(query, ct);

    /// <summary>Reads the store below the caching wrapper, so a stale entry of the cache never decides a state or a conflict (D559).</summary>
    private ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindBelowTheCacheAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct) =>
        store is IUncachedSubscriptionReads uncached
            ? uncached.FindForDeliveryUncachedAsync(type, companies, users, ct)
            : store.FindForDeliveryAsync(type, companies, users, ct);

    public ValueTask<FailureOr<IReadOnlyList<SubscriptionCount>>> CountSubscriptionsAsync(SubscriptionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return store.CountAsync(query, ct);
    }

    public async ValueTask<FailureOr<Subscription>> GetSubscriptionAsync(Guid id, CancellationToken ct)
    {
        var stored = await store.GetAsync(id, ct);
        return stored.IsFailure ? stored.Failure : stored.Value ?? (FailureOr<Subscription>)NotFound(id);
    }

    public async ValueTask<FailureOr<Subscription>> CreateAsync(SubscriptionDraft draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var recipients = draft.Recipients ?? SubscriptionRecipients.ScopeUsers;
        var error = SubscriptionDraftRules.Check(draft) ?? await ValidationOrConflictAsync(draft, recipients, stored: null, ct);
        if (error is not null)
        {
            return error;
        }

        var now = time.GetUtcNow();
        var subscription = new Subscription(
            Guid.CreateVersion7(now), 1, draft.Owner, draft.Type, draft.Kind, draft.Channel, draft.Settings, recipients, draft.Mandatory,
            now.UtcDateTime, now.UtcDateTime);
        error = await store.AddAsync(subscription, ct);
        return error is null ? subscription : error;
    }

    public async ValueTask<FailureOr<Subscription>> UpdateAsync(Guid id, int expectedRevision, SubscriptionDraft draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (SubscriptionDraftRules.Check(draft) is { } brokenRule)
        {
            return brokenRule;
        }

        var stored = await store.GetAsync(id, ct);
        if (stored.IsFailure || stored.Value is null)
        {
            return stored.Failure ?? NotFound(id);
        }

        var recipients = draft.Recipients ?? SubscriptionRecipients.ScopeUsers;
        var error = await ValidationOrConflictAsync(draft, recipients, stored.Value, ct);
        if (error is not null)
        {
            return error;
        }

        var updated = stored.Value with
        {
            Revision = stored.Value.Revision + 1,
            Kind = draft.Kind,
            Channel = draft.Channel,
            Settings = draft.Settings,
            Recipients = recipients,
            Mandatory = draft.Mandatory,
            LastModifiedAtUtc = time.GetUtcNow().UtcDateTime,
        };
        error = await store.UpdateAsync(updated, expectedRevision, ct);
        return error is null ? updated : error;
    }

    public ValueTask<Failure?> DeleteAsync(Guid id, CancellationToken ct) => store.DeleteAsync(id, ct);

    private List<Subscription> Applied(MessageType type, IReadOnlyList<Subscription> subscriptions, UserProfile? user, CompanyId? company)
    {
        var channels = MessageChannels.Of(registry, type);
        return user is not null ? AppliedToUser(channels, subscriptions, user)
            : company is { } c ? SubscriptionResolver.AppliedToCompany(channels, subscriptions, c)
            : SubscriptionResolver.AppliedDefaults(channels, subscriptions);
    }

    private List<Subscription> AppliedToUser(List<ChannelDescriptor> channels, IReadOnlyList<Subscription> subscriptions, UserProfile user)
    {
        var resolution = SubscriptionResolver.Resolve(
            channels, NotificationScope.ForUsers(new[] { user.Id }), subscriptions, [user], [], options.Value.DefaultLanguage);
        var target = new DeliveryTarget(DeliveryTargetKind.User, user.Id.Value);
        var appliedIds = resolution.Deliveries
            .Where(route => route.Target == target)
            .Select(static route => ((ResolutionTrace)route.Trace!).Applied.Id)
            .Concat(resolution.OptOuts.Where(decision => decision.Target == target).Select(static decision => decision.OptOut.Id))
            .Distinct();
        return [.. appliedIds.Select(id => subscriptions.First(subscription => subscription.Id == id))];
    }

    private IEnumerable<MessageTypeDescriptor> RoutedMessageTypes(MessageType? only) =>
        registry.MessageTypes.Where(type => _scopedEventTypes.Contains(type.EventType) && (only is null || type.Type == only));

    private async ValueTask<FailureOr<UserProfile?>> ProfileOfAsync(UserId user, CancellationToken ct)
    {
        var profiles = await directory.GetUsersAsync([user], ct);
        return profiles.IsFailure ? profiles.Failure : profiles.Value.FirstOrDefault(profile => profile.Id == user);
    }

    private async ValueTask<Failure?> ValidationOrConflictAsync(
        SubscriptionDraft draft, SubscriptionRecipients recipients, Subscription? stored, CancellationToken ct) =>
        ValidationError(draft, recipients, stored)
        ?? await NamedUsersErrorAsync(draft, recipients, ct)
        ?? await ConflictAsync(draft, recipients, stored?.Id, ct);

    private Failure? ValidationError(SubscriptionDraft draft, SubscriptionRecipients recipients, Subscription? stored)
    {
        var type = RoutedMessageTypes(draft.Type).FirstOrDefault();
        return type is null
                ? Invalid($"The message type {draft.Type.Name} must be registered and have a scope function, so that the subscription router routes it. Give the scope function with WithScope.")
            : stored is not null && ChangesTheIdentity(stored, draft, recipients)
                ? Invalid($"An update must keep the owner, the message type, and the recipient kind of subscription {stored.Id}. It has the owner level {stored.Owner.Level}, the message type {stored.Type.Name}, and the recipients {stored.Recipients.Kind}.")
            : draft.Kind == SubscriptionKind.OptOut ? OptOutChannelError(draft, type)
            : ChannelSubscriptionError(draft, type);
    }

    private static bool ChangesTheIdentity(Subscription stored, SubscriptionDraft draft, SubscriptionRecipients recipients) =>
        stored.Owner != draft.Owner || stored.Type != draft.Type || stored.Recipients.Kind != recipients.Kind;

    private static Failure? OptOutChannelError(SubscriptionDraft draft, MessageTypeDescriptor type) =>
        draft.Channel is { } channel && !type.Channels.Contains(channel) ? UnregisteredChannel(channel, type) : null;

    private Failure? ChannelSubscriptionError(SubscriptionDraft draft, MessageTypeDescriptor type)
    {
        var channelId = draft.Channel.GetValueOrDefault();
        var settings = draft.Settings!;
        var channel = type.Channels.Contains(channelId) ? registry.FindChannel(channelId) : null;
        return channel is null ? UnregisteredChannel(channelId, type)
            : settings.GetType() != channel.SettingsType
                ? Invalid($"The settings of the channel {channel.Id.Name} must have the type {channel.SettingsType.Name}. They have the type {settings.GetType().Name}.")
            : SettingsLanguageError(settings, channel) ?? SettingsValidatorError(settings, channel);
    }

    private static Failure UnregisteredChannel(ChannelId channel, MessageTypeDescriptor type) =>
        Invalid($"The channel {channel.Name} must be a channel of the message type {type.Type.Name}, which has the channels {string.Join(", ", type.Channels.Select(static id => id.Name))}.");

    private static Failure? SettingsLanguageError(ChannelSettings settings, ChannelDescriptor channel) =>
        settings is not ILanguageSettings { Language: { } language } ? null
        : (channel.Features & ChannelFeatures.Languages) == 0
            ? Invalid($"The settings must have no language, because the channel {channel.Id.Name} has no feature Languages.")
        : !IsKnownCulture(language)
            ? Invalid($"The language of the settings must be the name of a known culture, for example en-US. The given language, with {language.Length} characters, is not a known culture.")
        : null;

    private Failure? SettingsValidatorError(ChannelSettings settings, ChannelDescriptor channel) =>
        validators.FirstOrDefault(validator => validator.Channel == channel.Id)?.Validate(settings, channel.Features) is { } error
            ? Invalid($"The settings validator of the channel {channel.Id.Name} rejects the settings with {error.Type.Name}: {error.Message ?? "the validator gave no message."}")
            : null;

    private async ValueTask<Failure?> NamedUsersErrorAsync(SubscriptionDraft draft, SubscriptionRecipients recipients, CancellationToken ct)
    {
        if (draft.Kind != SubscriptionKind.Channel || recipients.Kind != RecipientKind.NamedUsers)
        {
            return null;
        }

        var profiles = await directory.GetUsersAsync(recipients.Users, ct);
        if (profiles.IsFailure)
        {
            return profiles.Failure;
        }

        var unknownPosition = recipients.Users.Index()
            .Where(user => !profiles.Value.Any(profile => profile.Id == user.Item))
            .Select(static user => user.Index + 1)
            .FirstOrDefault();
        return unknownPosition > 0
                ? Invalid($"Each named user must be a user of the recipient directory. The directory has no profile for named user {unknownPosition} of {recipients.Users.Count}.")
            : draft.Owner.Company is { } company && profiles.Value.Any(profile => profile.Company != company)
                ? Invalid($"Each named user of a company subscription must belong to the company {company.Value}. A named user belongs to another company.")
            : null;
    }

    private async ValueTask<Failure?> ConflictAsync(
        SubscriptionDraft draft, SubscriptionRecipients recipients, Guid? updated, CancellationToken ct)
    {
        CompanyId? companyOfTheUser = null;
        if (draft.Owner.User is { } user)
        {
            var profile = await ProfileOfAsync(user, ct);
            if (profile.IsFailure)
            {
                return profile.Failure;
            }

            companyOfTheUser = profile.Value?.Company;
        }

        var company = draft.Owner.Company ?? companyOfTheUser;
        var existing = await FindBelowTheCacheAsync(
            draft.Type, company is { } c ? [c] : [], draft.Owner.User is { } u ? [u] : [], ct);
        if (existing.IsFailure)
        {
            return existing.Failure;
        }

        foreach (var subscription in existing.Value)
        {
            if (subscription.Id != updated && ConflictsWith(subscription, draft, recipients, companyOfTheUser))
            {
                return ConflictWith(subscription, draft, recipients, companyOfTheUser);
            }
        }

        return null;
    }

    private static Failure ConflictWith(Subscription stored, SubscriptionDraft draft, SubscriptionRecipients recipients, CompanyId? companyOfTheUser) =>
        new(FailureTypes.Conflict, IsLockedByAMandatorySubscription(stored, draft, recipients, companyOfTheUser)
            ? $"The mandatory subscription {stored.Id} of the level {stored.Owner.Level} for the channel {stored.Channel?.Name} locks this channel for each lower level (rule 2.4.5). An opt-out for all channels is allowed."
            : $"The owner already has the subscription {stored.Id} for the message type {stored.Type.Name}, which conflicts with the change (rules 2.4.1 to 2.4.3). Update or delete that subscription.");

    private static bool ConflictsWith(Subscription stored, SubscriptionDraft draft, SubscriptionRecipients recipients, CompanyId? companyOfTheUser) =>
        (stored.Owner == draft.Owner && IsTheSameSubscriptionOfTheOwner(stored, draft, recipients))
        || IsLockedByAMandatorySubscription(stored, draft, recipients, companyOfTheUser);

    private static bool IsTheSameSubscriptionOfTheOwner(Subscription stored, SubscriptionDraft draft, SubscriptionRecipients recipients) =>
        (stored.Channel == draft.Channel && stored.Recipients.Kind == recipients.Kind)
        || (IsOptOutForAllChannels(draft.Kind, draft.Channel) && stored.Recipients.Kind == RecipientKind.ScopeUsers)
        || (recipients.Kind == RecipientKind.ScopeUsers && IsOptOutForAllChannels(stored.Kind, stored.Channel));

    private static bool IsLockedByAMandatorySubscription(
        Subscription stored, SubscriptionDraft draft, SubscriptionRecipients recipients, CompanyId? companyOfTheUser) =>
        draft.Owner.Level != SubscriptionLevel.Default
        && draft.Channel is not null
        && (draft.Kind == SubscriptionKind.OptOut || recipients.Kind == RecipientKind.ScopeUsers)
        && stored.Mandatory
        && stored.Channel == draft.Channel
        && (stored.Owner.Level == SubscriptionLevel.Default
            || (draft.Owner.Level == SubscriptionLevel.User && stored.Owner.Company is { } owner && owner == companyOfTheUser));

    private static bool IsOptOutForAllChannels(SubscriptionKind kind, ChannelId? channel) => kind == SubscriptionKind.OptOut && channel is null;

    private static bool IsKnownCulture(string name)
    {
        try
        {
            _ = CultureInfo.GetCultureInfo(name, predefinedOnly: true);
            return true;
        }
        catch (CultureNotFoundException)
        {
            return false;
        }
    }

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);

    private static Failure NotFound(Guid id) => new(FailureTypes.NotFound, $"The store has no subscription with the id {id}.");
}
