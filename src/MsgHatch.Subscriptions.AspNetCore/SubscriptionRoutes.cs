using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Subscriptions.Api.Contracts;
using MsgHatch.Subscriptions.Management;
using MsgHatch.Subscriptions.Verification;
using static MsgHatch.ErrorProblems;

namespace MsgHatch.Subscriptions.AspNetCore;

/// <summary>
/// The routes of one route group (section 4.17). With no signed-in user function, the routes serve each owner and take
/// the tenant from the query parameter <c>tenantId</c>, when <see cref="SubscriptionEndpointOptions.CanAccess"/> allows it
/// (D369). With it, they are the <c>/me</c> routes of the signed-in user, which take the tenant and the allowed channels
/// from their own options (D154, D385).
/// </summary>
internal sealed class SubscriptionRoutes(
    Func<ClaimsPrincipal, UserId?>? signedInUser, Func<ClaimsPrincipal, TenantId?>? signedInTenant, IReadOnlySet<ChannelId>? signedInChannels)
{
    private static readonly SubscriptionRequestJson _requests = SubscriptionRequestJson.Default;
    private static readonly SubscriptionResponseJson _responses = SubscriptionResponseJson.Default;

    public void MapTo(RouteGroupBuilder group)
    {
        group.MapGet(SubscriptionApiRoutes.Channels, (Delegate)GetChannelsAsync);
        group.MapGet(SubscriptionApiRoutes.MessageTypes, GetMessageTypesAsync);
        group.MapGet(SubscriptionApiRoutes.Subscriptions, GetSubscriptionsAsync);
        group.MapGet(SubscriptionApiRoutes.Subscription, GetSubscriptionAsync);
        group.MapGet(SubscriptionApiRoutes.Counts, CountSubscriptionsAsync);
        group.MapPost(SubscriptionApiRoutes.Subscriptions, (Delegate)CreateAsync);
        group.MapPut(SubscriptionApiRoutes.Subscription, UpdateAsync);
        group.MapDelete(SubscriptionApiRoutes.Subscription, DeleteAsync);
    }

    /// <summary>Maps <c>POST /verification</c>, only on the group with no <c>/me</c> (D163).</summary>
    public static void MapVerificationTo(RouteGroupBuilder group) => group.MapPost(SubscriptionApiRoutes.Verification, (Delegate)VerifyAsync);

    private static async Task<IResult> VerifyAsync(HttpContext context)
    {
        var key = await TenantRequests.KeyOfAsync(context, CanAccessOf(context));
        if (key.IsFailure)
        {
            return Problem(key.Failure);
        }

        var request = RequestValues.VerificationRequestOf(await ReadAsync(context, _requests.RoutingVerificationBody));
        if (request.IsFailure)
        {
            return Problem(request.Failure);
        }

        var verifier = context.RequestServices.GetRequiredKeyedService<IRoutingVerifier>(key.Value);
        var registry = context.RequestServices.GetRequiredService<IContentTypeRegistry>();
        return Json(
            await verifier.VerifyAsync(request.Value, context.RequestAborted),
            report => RoutingVerificationResponse.From(report, registry),
            _responses.RoutingVerificationResponse);
    }

    private Task<IResult> GetChannelsAsync(HttpContext context) =>
        RunAsync(context, async caller => Json(
            await caller.Queries.GetChannelsAsync(context.RequestAborted),
            channels => [.. channels.Where(channel => caller.Allows(channel.Id)).Select(ChannelResponse.From)],
            _responses.IReadOnlyListChannelResponse));

    private Task<IResult> GetMessageTypesAsync(HttpContext context, string? messageType, string? companyId, string? userId) =>
        RunAsync(context, async caller =>
        {
            var query = caller.MessageTypeQueryOf(messageType, companyId, userId);
            return query.IsFailure ? Problem(query.Failure) : Json(
                await caller.Queries.GetMessageTypesAsync(query.Value, context.RequestAborted),
                states => [.. states.Select(state => MessageTypeResponse.From(state, caller.Registry))],
                _responses.IReadOnlyListMessageTypeResponse);
        });

    private Task<IResult> GetSubscriptionsAsync(
        HttpContext context, string? messageType, string? companyId, string? userId, string? level, string? kind, string? channel, string? mandatory,
        string? limit, string? after) =>
        RunAsync(context, async caller =>
        {
            var query = caller.SubscriptionQueryOf(messageType, companyId, userId, level, new SubscriptionFilterTexts(kind, channel, mandatory), limit, after);
            return query.IsFailure ? Problem(query.Failure) : Json(
                await caller.Queries.GetSubscriptionsAsync(query.Value, context.RequestAborted),
                page => SubscriptionPageResponse.From(page, caller.Registry),
                _responses.SubscriptionPageResponse);
        });

    private Task<IResult> CountSubscriptionsAsync(
        HttpContext context, string? messageType, string? companyId, string? userId, string? level, string? kind, string? channel, string? mandatory) =>
        RunAsync(context, async caller =>
        {
            var query = caller.SubscriptionQueryOf(messageType, companyId, userId, level, new SubscriptionFilterTexts(kind, channel, mandatory));
            return query.IsFailure ? Problem(query.Failure) : Json(
                await caller.Queries.CountSubscriptionsAsync(query.Value, context.RequestAborted),
                static counts => [.. counts.Select(SubscriptionCountResponse.From)],
                _responses.IReadOnlyListSubscriptionCountResponse);
        });

    private Task<IResult> GetSubscriptionAsync(HttpContext context, Guid id) =>
        RunAsync(context, async caller => Json(
            await caller.GetOwnedAsync(id, context.RequestAborted),
            subscription => SubscriptionResponse.From(subscription, caller.Registry),
            _responses.SubscriptionResponse));

    private Task<IResult> CreateAsync(HttpContext context) =>
        RunAsync(context, async caller =>
        {
            var draft = caller.DraftOf(await ReadAsync(context, _requests.SubscriptionRequest));
            if (draft.IsFailure)
            {
                return Problem(draft.Failure);
            }

            var created = await caller.Commands.CreateAsync(draft.Value, context.RequestAborted);
            if (created.IsFailure)
            {
                return Problem(created.Failure);
            }

            context.Response.Headers.Location = caller.LocationOf(context.Request, created.Value.Id);
            return TypedResults.Json(
                SubscriptionResponse.From(created.Value, caller.Registry), _responses.SubscriptionResponse, statusCode: StatusCodes.Status201Created);
        });

    private Task<IResult> UpdateAsync(HttpContext context, Guid id) =>
        RunAsync(context, async caller =>
        {
            var request = await ReadAsync(context, _requests.SubscriptionRequest);
            var draft = caller.DraftOf(request);
            if (draft.IsFailure)
            {
                return Problem(draft.Failure);
            }

            if (request.Value.Revision is not { } revision)
            {
                return Problem(new Failure(FailureTypes.ValidationFailed, $"The body of an update of subscription {id} must have the field revision, the revision that the caller read. It is null."));
            }

            return await caller.OwnerErrorAsync(id, context.RequestAborted) is { } ownerError ? Problem(ownerError) : Json(
                await caller.Commands.UpdateAsync(id, revision, draft.Value, context.RequestAborted),
                subscription => SubscriptionResponse.From(subscription, caller.Registry),
                _responses.SubscriptionResponse);
        });

    private Task<IResult> DeleteAsync(HttpContext context, Guid id) =>
        RunAsync(context, async caller =>
        {
            var error = await caller.OwnerErrorAsync(id, context.RequestAborted)
                ?? await caller.Commands.DeleteAsync(id, context.RequestAborted);
            return error is null ? TypedResults.NoContent() : Problem(error);
        });

    private async Task<IResult> RunAsync(HttpContext context, Func<Caller, Task<IResult>> action)
    {
        var registry = context.RequestServices.GetRequiredService<IContentTypeRegistry>();
        if (signedInUser is null)
        {
            var key = await TenantRequests.KeyOfAsync(context, CanAccessOf(context));
            return key.IsFailure
                ? Problem(key.Failure)
                : await action(new Caller(context.RequestServices, key.Value, registry, SignedInUser: null, key.Value.Tenant));
        }

        if (signedInUser(context.User) is not { } user)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden);
        }

        var signedInKey = await SignedInKeyAsync(context);
        return signedInKey.IsFailure
            ? Problem(signedInKey.Failure)
            : await action(new Caller(context.RequestServices, signedInKey.Value, registry, user, QueryTenant: null, signedInChannels));
    }

    private async ValueTask<FailureOr<TenantKey>> SignedInKeyAsync(HttpContext context) =>
        signedInTenant?.Invoke(context.User) is { } tenant ? await TenantRequests.KnownKeyAsync(context, tenant) : TenantKey.None;

    private static Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>? CanAccessOf(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<SubscriptionEndpointOptions>()?.CanAccess;

    private static async Task<FailureOr<T>> ReadAsync<T>(HttpContext context, JsonTypeInfo<T> typeInfo)
        where T : class
    {
        try
        {
            return await context.Request.ReadFromJsonAsync(typeInfo, context.RequestAborted) is { } request
                ? request
                : new Failure(FailureTypes.ValidationFailed, $"The body must be a JSON object of {typeof(T).Name}. It is the JSON null.");
        }
        catch (JsonException exception)
        {
            return new Failure(FailureTypes.ValidationFailed, exception.Message);
        }
    }

    private static IResult Json<T, TResponse>(FailureOr<T> result, Func<T, TResponse> toResponse, JsonTypeInfo<TResponse> typeInfo) =>
        result.IsFailure ? Problem(result.Failure) : TypedResults.Json(toResponse(result.Value), typeInfo);
}
