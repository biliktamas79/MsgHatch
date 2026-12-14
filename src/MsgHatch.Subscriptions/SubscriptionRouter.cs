using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.Resolution;

namespace MsgHatch.Subscriptions;

/// <summary>
/// The router of the message types with no router of their own (D97, D99, D147). It runs the routing procedure of
/// section 4.17 with the store and the directory of its tenant key (D116, D126): the scope, the directory, one store
/// call, the profiles of the fixed subscriptions, and the resolution.
/// </summary>
/// <typeparam name="TEvent">The type of the domain event.</typeparam>
internal sealed class SubscriptionRouter<TEvent> : IMessageRouter<TEvent>
{
    private readonly Func<TEvent, NotificationScope> _scope;
    private readonly ISubscriptionStore _store;
    private readonly IRecipientDirectory _directory;
    private readonly IMessageRegistry _registry;
    private readonly string _defaultLanguage;
    private readonly ILogger _logger;

    public SubscriptionRouter(
        ISubscriptionStore store,
        IRecipientDirectory directory,
        IMessageRegistry registry,
        IOptions<MsgHatchOptions> options,
        SubscriptionMessage<TEvent>? message = null,
        ILogger<SubscriptionRouter<TEvent>>? logger = null)
    {
        _scope = message?.Scope ?? throw new InvalidOperationException(
            $"The message type of the event type {typeof(TEvent).Name} has no scope function, so the subscription router cannot route it. Register one with WithScope.");
        _store = store;
        _directory = directory;
        _registry = registry;
        _defaultLanguage = options.Value.DefaultLanguage;
        _logger = logger ?? NullLogger<SubscriptionRouter<TEvent>>.Instance;
    }

    public async ValueTask<FailureOr<IReadOnlyList<MessageRoute>>> RouteAsync(ReceivedMessage<TEvent> message, CancellationToken ct)
    {
        var resolution = await ResolveAsync(
            message.Event, message.Type, new MessageContext(message.Delivery.Id, message.Tenant, message.Flags), ct);
        return resolution.IsFailure ? resolution.Failure : FailureOr<IReadOnlyList<MessageRoute>>.ForValue(resolution.Value.Deliveries);
    }

    /// <summary>The routing procedure with the opt-out decisions, which the routing verifier needs for its rows (section 4.18).</summary>
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    internal async ValueTask<FailureOr<SubscriptionResolution>> ResolveAsync(
        TEvent domainEvent, MessageType type, MessageContext context, CancellationToken ct)
    {
        var channels = MessageChannels.Of(_registry, type);
        var scope = _scope(domainEvent);
        var profiles = new LoadedProfiles();
        var error = await LoadScopeAsync(scope, channels, profiles, ct);
        if (error is not null)
        {
            return error;
        }

        var companies = profiles.Companies(scope);
        var subscriptions = await _store.FindForDeliveryAsync(type, companies, profiles.ScopeUsers, ct);
        if (subscriptions.IsFailure)
        {
            return subscriptions.Failure;
        }

        error = await LoadFixedProfilesAsync(scope, companies, subscriptions.Value, channels, profiles, ct);
        if (error is not null)
        {
            return error;
        }

        var resolution = SubscriptionResolver.Resolve(
            channels, scope, subscriptions.Value, profiles.Users, profiles.CompanyProfiles, _defaultLanguage);
        LogOptOuts(type, context, resolution.OptOuts);
        return resolution;
    }

    private async ValueTask<Failure?> LoadScopeAsync(
        NotificationScope scope, List<ChannelDescriptor> channels, LoadedProfiles profiles, CancellationToken ct)
    {
        if (scope.Company is not { } company)
        {
            profiles.ScopeUsers = Distinct(scope.Users.Span);
            return await profiles.AddUsersAsync(_directory.GetUsersAsync(profiles.ScopeUsers, ct));
        }

        profiles.ScopeCompanies = [company];
        var error = await profiles.AddCompaniesAsync(_directory.GetCompaniesAsync(profiles.ScopeCompanies, ct));
        if (error is not null || !channels.Exists(static channel => (channel.Features & ChannelFeatures.GroupDelivery) == 0))
        {
            return error;
        }

        error = await profiles.AddUsersAsync(_directory.GetCompanyUsersAsync(company, ct));
        profiles.ScopeUsers = profiles.UserIds();
        return error;
    }

    private async ValueTask<Failure?> LoadFixedProfilesAsync(
        NotificationScope scope, List<CompanyId> companies, IReadOnlyList<Subscription> subscriptions, List<ChannelDescriptor> channels,
        LoadedProfiles profiles, CancellationToken ct)
    {
        if (scope.Company is null && CompaniesToLoad(subscriptions, channels, companies) is { } companiesToLoad)
        {
            var error = await profiles.AddCompaniesAsync(_directory.GetCompaniesAsync(companiesToLoad, ct));
            if (error is not null)
            {
                return error;
            }
        }

        var namedUsers = NamedUsersToLoad(subscriptions, channels, companies, profiles);
        return namedUsers.Length == 0 ? null : await profiles.AddUsersAsync(_directory.GetUsersAsync(namedUsers, ct));
    }

    /// <summary>Gives the companies of a user scope whose fixed subscriptions need their profile, or null for none (D554).</summary>
    private static List<CompanyId>? CompaniesToLoad(IReadOnlyList<Subscription> subscriptions, List<ChannelDescriptor> channels, List<CompanyId> companies)
    {
        List<CompanyId>? toLoad = null;
        foreach (var company in companies)
        {
            if (HasSubscriptionForTheCompany(subscriptions, channels, company))
            {
                (toLoad ??= []).Add(company);
            }
        }

        return toLoad;
    }

    private static bool HasSubscriptionForTheCompany(IReadOnlyList<Subscription> subscriptions, List<ChannelDescriptor> channels, CompanyId company)
    {
        foreach (var subscription in subscriptions)
        {
            if (IsDeliveredOn(subscription, channels) && NeedsTheProfileOf(company, subscription))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A subscription for the company needs the address and the language of the company, and a subscription for addresses of the company its default language.</summary>
    private static bool NeedsTheProfileOf(CompanyId company, Subscription subscription) => subscription.Recipients.Kind switch
    {
        RecipientKind.Company => subscription.Owner.Level == SubscriptionLevel.Default || subscription.Owner.Company == company,
        RecipientKind.Addresses => subscription.Owner.Company == company,
        _ => false,
    };

    private static UserId[] NamedUsersToLoad(
        IReadOnlyList<Subscription> subscriptions, List<ChannelDescriptor> channels, List<CompanyId> companies, LoadedProfiles profiles)
    {
        var toLoad = new List<UserId>();
        HashSet<UserId>? loading = null;
        HashSet<CompanyId>? companySet = null;
        foreach (var subscription in subscriptions)
        {
            if (subscription.Recipients.Kind != RecipientKind.NamedUsers
                || !IsDeliveredOn(subscription, channels)
                || !(subscription.Owner.Level == SubscriptionLevel.Default
                    || (subscription.Owner.Company is { } owner && (companySet ??= [.. companies]).Contains(owner))))
            {
                continue;
            }

            foreach (var user in subscription.Recipients.Users)
            {
                if (!profiles.WasAskedFor(user) && (loading ??= []).Add(user))
                {
                    toLoad.Add(user);
                }
            }
        }

        return [.. toLoad];
    }

    private static bool IsDeliveredOn(Subscription subscription, List<ChannelDescriptor> channels)
    {
        if (subscription.Kind != SubscriptionKind.Channel)
        {
            return false;
        }

        foreach (var channel in channels)
        {
            if (channel.Id == subscription.Channel)
            {
                return true;
            }
        }

        return false;
    }

    private static UserId[] Distinct(ReadOnlySpan<UserId> users)
    {
        var seen = new HashSet<UserId>(users.Length);
        var distinct = new List<UserId>(users.Length);
        foreach (var user in users)
        {
            if (seen.Add(user))
            {
                distinct.Add(user);
            }
        }

        return [.. distinct];
    }

    private void LogOptOuts(MessageType type, MessageContext context, IReadOnlyList<OptOutDecision> optOuts)
    {
        for (var position = 0; position < optOuts.Count; position++)
        {
            var decision = optOuts[position];
            var target = decision.Target;
            var userId = target.Kind == DeliveryTargetKind.User ? target.Id : null;
            var companyId = target.Kind == DeliveryTargetKind.Company ? target.Id : null;
            _logger.OptOutApplied(
                context.MessageId, type.Name, decision.Channel.Name, decision.OptOut.Id, decision.OptOut.Owner.Level, userId, companyId,
                context.Tenant?.Value, context.Flags);
        }
    }

    /// <summary>The profiles that the router loaded for one event. The directory was asked for each scope user.</summary>
    private sealed class LoadedProfiles
    {
        private HashSet<UserId> _scopeUserSet = [];
        private UserId[] _scopeUsers = [];

        public UserId[] ScopeUsers
        {
            get => _scopeUsers;
            set
            {
                _scopeUsers = value;
                _scopeUserSet = [.. value];
            }
        }

        public List<UserProfile> Users { get; } = [];

        public List<CompanyProfile> CompanyProfiles { get; } = [];

        public bool WasAskedFor(UserId user) => _scopeUserSet.Contains(user);

        public UserId[] UserIds() => [.. Users.ConvertAll(static user => user.Id)];

        /// <summary>The list of the scope company, which the directory and the store both get (D554), or null for a user scope.</summary>
        public List<CompanyId>? ScopeCompanies { get; set; }

        public List<CompanyId> Companies(NotificationScope scope)
        {
            if (ScopeCompanies is { } scopeCompanies)
            {
                return scopeCompanies;
            }

            var companies = new List<CompanyId>();
            var seen = new HashSet<CompanyId>();
            foreach (var user in Users)
            {
                if (user.Company is { } userCompany && _scopeUserSet.Contains(user.Id) && seen.Add(userCompany))
                {
                    companies.Add(userCompany);
                }
            }

            return companies;
        }

        public async ValueTask<Failure?> AddUsersAsync(ValueTask<FailureOr<IReadOnlyList<UserProfile>>> load)
        {
            var users = await load;
            if (users.IsFailure)
            {
                return users.Failure;
            }

            foreach (var user in users.Value)
            {
                Users.Add(user);
            }

            return null;
        }

        public async ValueTask<Failure?> AddCompaniesAsync(ValueTask<FailureOr<IReadOnlyList<CompanyProfile>>> load)
        {
            var companies = await load;
            if (companies.IsFailure)
            {
                return companies.Failure;
            }

            for (var index = 0; index < companies.Value.Count; index++)
            {
                CompanyProfiles.Add(companies.Value[index]);
            }

            return null;
        }
    }
}
