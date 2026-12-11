using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;
using static MsgHatch.ErrorProblems;
using static MsgHatch.AspNetCore.DeliveryRequestValues;

namespace MsgHatch.AspNetCore;

/// <summary>
/// The routes of the registry administration (section 4.20). The GET routes call <see cref="IRegistryQueries"/> of
/// <see cref="TenantKey.None"/>, because the registry belongs to the whole system (D269, D270). Each route writes its
/// errors as problem details with the status of <see cref="ErrorProblems"/> and the member <c>errorType</c> (D233). The
/// POST route of the channel check (D283), and the PUT and DELETE routes of the settings (D284), call
/// <see cref="IRegistryCommands"/> of <see cref="TenantKey.None"/>.
/// </summary>
internal static class RegistryRoutes
{
    private static readonly RegistryRequestJson _requests = RegistryRequestJson.Default;
    private static readonly RegistryResponseJson _responses = RegistryResponseJson.Default;

    public static void MapTo(RouteGroupBuilder group)
    {
        group.MapGet(RegistryApiRoutes.Channels, (Delegate)GetChannelsAsync);
        group.MapGet(RegistryApiRoutes.ChannelHistory, GetChannelHistoryAsync);
        group.MapPost(RegistryApiRoutes.ChannelCheck, CheckChannelAsync);
        group.MapGet(RegistryApiRoutes.MessageTypes, (Delegate)GetMessageTypesAsync);
        group.MapPut(RegistryApiRoutes.Channel, SaveChannelAsync);
        group.MapDelete(RegistryApiRoutes.Channel, ResetChannelAsync);
        group.MapPut(RegistryApiRoutes.MessageType, SaveMessageTypeAsync);
        group.MapDelete(RegistryApiRoutes.MessageType, ResetMessageTypeAsync);
    }

    private static async Task<IResult> GetChannelsAsync(HttpContext context)
    {
        var channels = await Queries(context).GetChannelsAsync(context.RequestAborted);
        return channels.IsFailure ? Problem(channels.Failure) : TypedResults.Json<IReadOnlyList<RegistryChannelResponse>>(
            [.. channels.Value.Select(RegistryChannelResponse.From)], _responses.IReadOnlyListRegistryChannelResponse);
    }

    private static async Task<IResult> GetChannelHistoryAsync(HttpContext context, string channel)
    {
        var id = ChannelOf(channel);
        if (id.IsFailure)
        {
            return Problem(id.Failure!);
        }

        var history = await Queries(context).GetChannelHistoryAsync(id.Value, context.RequestAborted);
        return history.IsFailure ? Problem(history.Failure) : TypedResults.Json<IReadOnlyList<ChannelStateResponse>>(
            [.. history.Value.Select(ChannelStateResponse.From)], _responses.IReadOnlyListChannelStateResponse);
    }

    private static async Task<IResult> CheckChannelAsync(HttpContext context, string channel)
    {
        var id = ChannelOf(channel);
        return id.IsFailure ? Problem(id.Failure!) : Json(
            await Commands(context).CheckChannelAsync(id.Value, context.RequestAborted), ChannelCheckResponse.From, _responses.ChannelCheckResponse);
    }

    private static async Task<IResult> GetMessageTypesAsync(HttpContext context)
    {
        var types = await Queries(context).GetMessageTypesAsync(context.RequestAborted);
        return types.IsFailure ? Problem(types.Failure) : TypedResults.Json<IReadOnlyList<RegistryMessageTypeResponse>>(
            [.. types.Value.Select(RegistryMessageTypeResponse.From)], _responses.IReadOnlyListRegistryMessageTypeResponse);
    }

    private static Task<IResult> SaveChannelAsync(HttpContext context, string channel) =>
        DeliveryRoutes.WithBodyAsync(context, _requests.ChannelEntryRequest, async body =>
        {
            var id = ChannelOf(channel);
            return id.IsFailure ? Problem(id.Failure!) : Json(
                await Commands(context).SaveChannelAsync(
                    new ChannelEntry(id.Value, body.DisplayName, body.Description, body.Enabled, body.Revision, default), context.RequestAborted),
                ChannelEntryResponse.From, _responses.ChannelEntryResponse);
        });

    private static Task<IResult> SaveMessageTypeAsync(HttpContext context, string type) =>
        DeliveryRoutes.WithBodyAsync(context, _requests.MessageTypeEntryRequest, async body =>
        {
            var id = MessageTypeOf(type);
            var disabled = ChannelsOf(body.DisabledChannels ?? []);
            var invalid = id.Failure ?? disabled.Failure;
            return invalid is not null ? Problem(invalid) : Json(
                await Commands(context).SaveMessageTypeAsync(
                    new MessageTypeEntry(id.Value, body.DisplayName, body.Description, body.Enabled, disabled.Value, body.Revision, default),
                    context.RequestAborted),
                MessageTypeEntryResponse.From, _responses.MessageTypeEntryResponse);
        });

    private static async Task<IResult> ResetChannelAsync(HttpContext context, string channel)
    {
        var id = ChannelOf(channel);
        return id.IsFailure ? Problem(id.Failure!) : NoContent(await Commands(context).ResetChannelAsync(id.Value, context.RequestAborted));
    }

    private static async Task<IResult> ResetMessageTypeAsync(HttpContext context, string type)
    {
        var id = MessageTypeOf(type);
        return id.IsFailure ? Problem(id.Failure!) : NoContent(await Commands(context).ResetMessageTypeAsync(id.Value, context.RequestAborted));
    }

    private static IRegistryQueries Queries(HttpContext context) => context.RequestServices.GetRequiredKeyedService<IRegistryQueries>(TenantKey.None);

    private static IRegistryCommands Commands(HttpContext context) => context.RequestServices.GetRequiredKeyedService<IRegistryCommands>(TenantKey.None);

    private static FailureOr<IReadOnlyList<ChannelId>> ChannelsOf(IReadOnlyList<string> names)
    {
        var channels = new ChannelId[names.Count];
        for (var position = 0; position < names.Count; position++)
        {
            var channel = ChannelOf(names[position]);
            if (channel.IsFailure)
            {
                return channel.Failure!;
            }

            channels[position] = channel.Value;
        }

        return channels;
    }

    private static IResult Json<T, TResponse>(FailureOr<T> result, Func<T, TResponse> toResponse, JsonTypeInfo<TResponse> typeInfo) =>
        result.IsFailure ? Problem(result.Failure!) : TypedResults.Json(toResponse(result.Value), typeInfo);

    private static IResult NoContent(Failure? error) => error is null ? TypedResults.NoContent() : Problem(error);
}
