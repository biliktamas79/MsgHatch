using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.Api.Contracts;
using MsgHatch.Subscriptions.Management;

namespace MsgHatch.Subscriptions.AspNetCore;

/// <summary>The query texts <c>kind</c>, <c>channel</c>, and <c>mandatory</c> of a subscription list or count (D560).</summary>
internal readonly record struct SubscriptionFilterTexts(string? Kind, string? Channel, string? Mandatory);

/// <summary>
/// The queries and the commands of the tenant of one request, and the signed-in user of a <c>/me</c> route (D231). A
/// <c>/me</c> route uses only the user-level subscriptions of that user, and gives the same 404 for an unknown id and for
/// another owner (D154). It names only the channels of <see cref="MySubscriptionEndpointOptions.Channels"/> (D385).
/// </summary>
internal sealed record Caller(
    IServiceProvider RequestServices,
    TenantKey Key,
    IContentTypeRegistry Registry,
    UserId? SignedInUser,
    TenantId? QueryTenant,
    IReadOnlySet<ChannelId>? AllowedChannels = null)
{
    private static readonly Failure _notStored = new(FailureTypes.NotFound, "The signed-in user has no subscription with the id of the route.");

    public ISubscriptionQueries Queries => RequestServices.GetRequiredKeyedService<ISubscriptionQueries>(Key);

    public ISubscriptionCommands Commands => RequestServices.GetRequiredKeyedService<ISubscriptionCommands>(Key);

    public FailureOr<MessageTypeQuery> MessageTypeQueryOf(string? messageType, string? companyId, string? userId)
    {
        var type = RequestValues.Optional(messageType, RequestValues.MessageTypeOf);
        if (type.IsFailure)
        {
            return type.Failure;
        }

        if (SignedInUser is { } user)
        {
            return new MessageTypeQuery { Type = type.Value, User = user };
        }

        var company = RequestValues.Optional(companyId, CompanyId.Create);
        var owner = RequestValues.Optional(userId, UserId.Create);
        return company.Failure ?? owner.Failure ?? (FailureOr<MessageTypeQuery>)new MessageTypeQuery
        {
            Type = type.Value,
            Company = company.Value,
            User = owner.Value,
        };
    }

    public FailureOr<SubscriptionQuery> SubscriptionQueryOf(
        string? messageType, string? companyId, string? userId, string? level, SubscriptionFilterTexts filters, string? limit = null, string? after = null)
    {
        var type = RequestValues.Optional(messageType, RequestValues.MessageTypeOf);
        var pageLimit = RequestValues.Optional(limit, RequestValues.LimitOf);
        var cursor = RequestValues.Optional(after, RequestValues.CursorOf);
        var kind = RequestValues.Optional(filters.Kind, RequestValues.KindOf);
        var channel = RequestValues.Optional(filters.Channel, RequestValues.ChannelOf);
        var mandatory = RequestValues.Optional(filters.Mandatory, RequestValues.MandatoryOf);
        if ((type.Failure ?? pageLimit.Failure ?? cursor.Failure ?? kind.Failure ?? channel.Failure ?? mandatory.Failure) is { } error)
        {
            return error;
        }

        var query = SignedInUser is { } user
            ? new SubscriptionQuery { Type = type.Value, User = user, Level = SubscriptionLevel.User }
            : OwnersQueryOf(type.Value, companyId, userId, level);
        return query.IsFailure
            ? query.Failure
            : query.Value with
            {
                Kind = kind.Value,
                Channel = channel.Value,
                Mandatory = mandatory.Value,
                Limit = pageLimit.Value ?? query.Value.Limit,
                After = cursor.Value,
            };
    }

    private static FailureOr<SubscriptionQuery> OwnersQueryOf(MessageType? type, string? companyId, string? userId, string? level)
    {
        var company = RequestValues.Optional(companyId, CompanyId.Create);
        var owner = RequestValues.Optional(userId, UserId.Create);
        var ownerLevel = RequestValues.Optional(level, RequestValues.LevelOf);
        return company.Failure ?? owner.Failure ?? ownerLevel.Failure
            ?? (FailureOr<SubscriptionQuery>)new SubscriptionQuery
            {
                Type = type,
                Company = company.Value,
                User = owner.Value,
                Level = ownerLevel.Value,
            };
    }

    public FailureOr<SubscriptionDraft> DraftOf(FailureOr<SubscriptionRequest> read)
    {
        if (read.IsFailure)
        {
            return read.Failure;
        }

        var request = read.Value;
        var owner = SignedInUser is { } user ? SubscriptionOwner.ForUser(user) : RequestValues.OwnerOf(request);
        var type = RequestValues.MessageTypeOf(request.MessageType);
        var channel = RequestValues.Optional(request.Channel, RequestValues.ChannelOf);
        var recipients = RequestValues.RecipientsOf(request.Recipients);
        var error = owner.Failure ?? type.Failure ?? channel.Failure ?? recipients.Failure
            ?? (Enum.IsDefined(request.Kind) ? null : new Failure(FailureTypes.ValidationFailed, $"The kind must be Channel or OptOut. It is {request.Kind}."));
        if ((error ?? NotAllowedError(channel.Value)) is { } failed)
        {
            return failed;
        }

        var settings = SettingsOf(request, channel.Value);
        return settings.IsFailure
            ? settings.Failure
            : new SubscriptionDraft
            {
                Owner = owner.Value,
                Type = type.Value,
                Kind = request.Kind,
                Channel = channel.Value,
                Settings = settings.Value,
                Recipients = recipients.Value,
                Mandatory = request.Mandatory,
            };
    }

    public bool Allows(ChannelId channel) => AllowedChannels is null || AllowedChannels.Contains(channel);

    private Failure? NotAllowedError(ChannelId? channel) => channel is not { } id || Allows(id) ? null : new Failure(
        FailureTypes.Rejected,
        $"A subscription of the /me routes must name a channel of MySubscriptionEndpointOptions.Channels. The channel {id.Name} is not in this set, which {AllowedText()}.");

    private string AllowedText() => AllowedChannels is { Count: > 0 } channels
        ? $"has {string.Join(", ", channels.Select(static channel => channel.Name).Order(StringComparer.Ordinal))}"
        : "is empty, so only an opt-out with no channel is allowed";

    public async Task<FailureOr<Subscription>> GetOwnedAsync(Guid id, CancellationToken ct)
    {
        var subscription = await Queries.GetSubscriptionAsync(id, ct);
        return SignedInUser is not { } user
            || (subscription.IsFailure && subscription.Failure.Type != FailureTypes.NotFound)
            || (subscription.IsSuccess && subscription.Value.Owner == SubscriptionOwner.ForUser(user))
                ? subscription
                : _notStored;
    }

    public async Task<Failure?> OwnerErrorAsync(Guid id, CancellationToken ct) =>
        SignedInUser is null ? null : (await GetOwnedAsync(id, ct)).Failure;

    public string LocationOf(HttpRequest request, Guid id)
    {
        var path = $"{request.PathBase.Add(request.Path).ToUriComponent().TrimEnd('/')}/{id}";
        return QueryTenant is { } tenant ? path + QueryString.Create("tenantId", tenant.Value) : path;
    }

    private FailureOr<ChannelSettings?> SettingsOf(SubscriptionRequest request, ChannelId? channel)
    {
        if (request.Settings is not { } json)
        {
            return (ChannelSettings?)null;
        }

        if (channel is not { } id)
        {
            return new Failure(FailureTypes.ValidationFailed, "A subscription with settings must have a channel. The field settings is set, and the field channel is null.");
        }

        var settings = request.SettingsType is { } settingsType ? SettingsJson.Read(Registry, settingsType, json) : SettingsJson.Read(Registry, id, json);
        return settings.IsFailure ? settings.Failure : settings.Value;
    }
}
