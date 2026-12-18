using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using static MsgHatch.ErrorProblems;
using static MsgHatch.AspNetCore.DeliveryRequestValues;

namespace MsgHatch.AspNetCore;

/// <summary>
/// The routes of the three route groups of the delivery management (section 4.19). Each route takes the optional query
/// parameter <c>tenantId</c> and calls <see cref="IDeliveryQueries"/> or <see cref="IDeliveryCommands"/> of that tenant key
/// (D289), when <see cref="DeliveryEndpointOptions.CanAccess"/> of its group allows it (D369), except the pause, resume,
/// purge, and test data routes of the third group: they act on all tenants, so a <c>tenantId</c> gives 400, and they ask
/// the rule of their group with no tenant (D475). Each route writes its errors as problem details with the status of <see cref="ErrorProblems"/> and the member
/// <c>errorType</c> (D233, D291).
/// </summary>
internal static class DeliveryRoutes
{
    private static readonly DeliveryRequestJson _requests = DeliveryRequestJson.Default;
    private static readonly DeliveryResponseJson _responses = DeliveryResponseJson.Default;

    public static void MapOverviewTo(RouteGroupBuilder group)
    {
        group.MapGet(DeliveryApiRoutes.Channels, (Delegate)GetChannelsAsync);
        group.MapGet(DeliveryApiRoutes.Traffic, (Delegate)GetTrafficAsync);
        group.MapGet(DeliveryApiRoutes.Inbox, (Delegate)GetReceivedMessagesAsync);
        group.MapPost(DeliveryApiRoutes.InboxRetry, (Delegate)RetryReceivedAsync);
        group.MapPost(DeliveryApiRoutes.InboxCancel, (Delegate)CancelReceivedAsync);
        group.MapGet(DeliveryApiRoutes.Outbox, (Delegate)GetOutgoingMessagesAsync);
        group.MapGet(DeliveryApiRoutes.OutgoingMessage, GetOutgoingMessageAsync);
        group.MapPost(DeliveryApiRoutes.OutboxRetry, (Delegate)RetryOutgoingAsync);
        group.MapPost(DeliveryApiRoutes.OutboxCancel, (Delegate)CancelOutgoingAsync);
    }

    public static void MapGlobalTo(RouteGroupBuilder group)
    {
        group.MapPost(DeliveryApiRoutes.ChannelPause, PauseAsync);
        group.MapPost(DeliveryApiRoutes.ChannelResume, ResumeAsync);
        group.MapPost(DeliveryApiRoutes.Purge, (Delegate)PurgeAsync);
        group.MapDelete(DeliveryApiRoutes.TestData, (Delegate)DeleteTestDataAsync);
    }

    public static void MapContentTo(RouteGroupBuilder group)
    {
        group.MapGet(DeliveryApiRoutes.ReceivedContent, GetReceivedContentAsync);
        group.MapGet(DeliveryApiRoutes.OutgoingContent, GetOutgoingContentAsync);
        group.MapGet(DeliveryApiRoutes.OutgoingAttachment, GetOutgoingAttachmentAsync);
    }

    private static Task<IResult> GetChannelsAsync(HttpContext context) =>
        RunQueryAsync(context, async queries => Json(
            await queries.GetChannelsAsync(context.RequestAborted),
            static channels => (IReadOnlyList<ChannelStatusResponse>)[.. channels.Select(ChannelStatusResponse.From)],
            _responses.IReadOnlyListChannelStatusResponse));

    private static Task<IResult> PauseAsync(HttpContext context, string channel) =>
        RunGlobalAsync(context, commands => WithBodyAsync(context, _requests.PauseRequest, async body =>
        {
            var id = ChannelOf(channel);
            return id.IsFailure ? Problem(id.Failure!) : NoContent(await commands.PauseChannelAsync(id.Value, body.Note, context.RequestAborted));
        }));

    private static Task<IResult> ResumeAsync(HttpContext context, string channel) =>
        RunGlobalAsync(context, async commands =>
        {
            var id = ChannelOf(channel);
            return id.IsFailure ? Problem(id.Failure!) : NoContent(await commands.ResumeChannelAsync(id.Value, context.RequestAborted));
        });

    private static Task<IResult> GetTrafficAsync(HttpContext context) =>
        RunQueryAsync(context, async queries =>
        {
            var query = TrafficQueryOf(context.Request.Query);
            return query.IsFailure ? Problem(query.Failure!) : Json(
                await queries.GetTrafficAsync(query.Value, context.RequestAborted), TrafficReportResponse.From, _responses.TrafficReportResponse);
        });

    private static Task<IResult> GetReceivedMessagesAsync(HttpContext context) =>
        RunQueryAsync(context, async queries =>
        {
            var query = InboxQueryOf(context.Request.Query);
            return query.IsFailure ? Problem(query.Failure!) : Json(
                await queries.GetReceivedMessagesAsync(query.Value, context.RequestAborted),
                static page => PageOf(page, ReceivedMessageSummaryResponse.From),
                _responses.MessagePageResponseReceivedMessageSummaryResponse);
        });

    private static Task<IResult> GetOutgoingMessagesAsync(HttpContext context) =>
        RunQueryAsync(context, async queries =>
        {
            var query = OutboxQueryOf(context.Request.Query);
            return query.IsFailure ? Problem(query.Failure!) : Json(
                await queries.GetOutgoingMessagesAsync(query.Value, context.RequestAborted),
                static page => PageOf(page, OutgoingMessageSummaryResponse.From),
                _responses.MessagePageResponseOutgoingMessageSummaryResponse);
        });

    private static Task<IResult> GetOutgoingMessageAsync(HttpContext context, Guid id) =>
        RunQueryAsync(context, async queries => Json(
            await queries.GetOutgoingMessageAsync(id, context.RequestAborted), OutgoingMessageDetailResponse.From, _responses.OutgoingMessageDetailResponse));

    private static Task<IResult> RetryReceivedAsync(HttpContext context) =>
        ActOnInboxAsync(context, static (commands, query, ct) => commands.RetryReceivedAsync(query, ct));

    private static Task<IResult> CancelReceivedAsync(HttpContext context) =>
        ActOnInboxAsync(context, static (commands, query, ct) => commands.CancelReceivedAsync(query, ct));

    private static Task<IResult> RetryOutgoingAsync(HttpContext context) =>
        ActOnOutboxAsync(context, static (commands, query, ct) => commands.RetryOutgoingAsync(query, ct));

    private static Task<IResult> CancelOutgoingAsync(HttpContext context) =>
        ActOnOutboxAsync(context, static (commands, query, ct) => commands.CancelOutgoingAsync(query, ct));

    private static Task<IResult> PurgeAsync(HttpContext context) =>
        RunGlobalAsync(context, commands => WithBodyAsync(context, _requests.PurgeRequest, async body => Json(
            await commands.PurgeAsync(Utc(body.FinishedBeforeUtc), body.MaxCount, context.RequestAborted),
            DeletedMessagesResponse.From,
            _responses.DeletedMessagesResponse)));

    private static Task<IResult> DeleteTestDataAsync(HttpContext context) =>
        RunGlobalAsync(context, async commands => Json(
            await commands.DeleteTestDataAsync(context.RequestAborted), DeletedMessagesResponse.From, _responses.DeletedMessagesResponse));

    private static Task<IResult> GetReceivedContentAsync(HttpContext context, Guid id) =>
        RunQueryAsync(context, async queries => Content(await queries.GetReceivedContentAsync(id, context.RequestAborted)));

    private static Task<IResult> GetOutgoingContentAsync(HttpContext context, Guid id) =>
        RunQueryAsync(context, async queries => Content(await queries.GetOutgoingContentAsync(id, context.RequestAborted)));

    private static Task<IResult> GetOutgoingAttachmentAsync(HttpContext context, Guid id, int position) =>
        RunQueryAsync(context, async queries =>
        {
            var attachment = await queries.GetOutgoingAttachmentAsync(id, position, context.RequestAborted);
            return attachment.IsFailure
                ? Problem(attachment.Failure!)
                : TypedResults.Stream(attachment.Value.Content, attachment.Value.ContentType, attachment.Value.FileName);
        });

    private static Task<IResult> ActOnInboxAsync(
        HttpContext context, Func<IDeliveryCommands, InboxQuery, CancellationToken, ValueTask<FailureOr<DeliveryActionResult>>> action) =>
        RunCommandAsync(context, commands => WithBodyAsync(context, _requests.InboxFilterRequest, async body =>
        {
            var query = InboxQueryOf(body);
            return query.IsFailure ? Problem(query.Failure!) : Json(
                await action(commands, query.Value, context.RequestAborted), DeliveryActionResponse.From, _responses.DeliveryActionResponse);
        }));

    private static Task<IResult> ActOnOutboxAsync(
        HttpContext context, Func<IDeliveryCommands, OutboxQuery, CancellationToken, ValueTask<FailureOr<DeliveryActionResult>>> action) =>
        RunCommandAsync(context, commands => WithBodyAsync(context, _requests.OutboxFilterRequest, async body =>
        {
            var query = OutboxQueryOf(body);
            return query.IsFailure ? Problem(query.Failure!) : Json(
                await action(commands, query.Value, context.RequestAborted), DeliveryActionResponse.From, _responses.DeliveryActionResponse);
        }));

    private static Task<IResult> RunQueryAsync(HttpContext context, Func<IDeliveryQueries, Task<IResult>> action) =>
        RunAsync(context, action);

    private static Task<IResult> RunCommandAsync(HttpContext context, Func<IDeliveryCommands, Task<IResult>> action) =>
        RunAsync(context, action);

    private static async Task<IResult> RunAsync<TService>(HttpContext context, Func<TService, Task<IResult>> action)
        where TService : notnull
    {
        var key = await TenantRequests.KeyOfAsync(context, CanAccessOf(context));
        return key.IsFailure
            ? Problem(key.Failure!)
            : await action(context.RequestServices.GetRequiredKeyedService<TService>(key.Value));
    }

    private static Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>? CanAccessOf(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<DeliveryEndpointOptions>()?.CanAccess;

    /// <summary>
    /// Runs a route that acts on all tenants: a <c>tenantId</c> gives 400, and then the route runs as a route with no
    /// <c>tenantId</c>, so it asks the rule of its group with no tenant, and uses the commands of <see cref="TenantKey.None"/> (D475).
    /// </summary>
    private static Task<IResult> RunGlobalAsync(HttpContext context, Func<IDeliveryCommands, Task<IResult>> action) =>
        context.Request.Query.ContainsKey(DeliveryApiRoutes.Query.TenantId)
            ? Task.FromResult<IResult>(Problem(new Failure(FailureTypes.ValidationFailed, "This route must have no tenantId, because it acts on all tenants. Remove the query parameter tenantId.")))
            : RunCommandAsync(context, action);

    private static MessagePageResponse<TResponse> PageOf<TSummary, TResponse>(MessagePage<TSummary> page, Func<TSummary, TResponse> response) =>
        new() { Items = [.. page.Items.Select(response)], Next = page.Next is { } next ? DeliveryApiRoutes.CursorText(next) : null };

    /// <summary>
    /// Reads the JSON body, and runs the action with it. The filter of the route group checked the content type before
    /// (D487). Invalid JSON gives 400 with the error type <see cref="FailureTypes.ValidationFailed"/>.
    /// </summary>
    public static async Task<IResult> WithBodyAsync<T>(HttpContext context, JsonTypeInfo<T> typeInfo, Func<T, Task<IResult>> action)
        where T : class
    {
        var body = await ReadAsync(context, typeInfo);
        return body.IsFailure ? Problem(body.Failure!) : await action(body.Value);
    }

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
        result.IsFailure ? Problem(result.Failure!) : TypedResults.Json(toResponse(result.Value), typeInfo);

    private static IResult Content(FailureOr<MessageContent> content) =>
        content.IsFailure ? Problem(content.Failure!) : TypedResults.Text(content.Value.Json, "application/json", Encoding.UTF8);

    private static IResult NoContent(Failure? error) => error is null ? TypedResults.NoContent() : Problem(error);
}
