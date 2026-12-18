using System.Text.Json;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;

namespace MsgHatch.Api.Client;

/// <summary>
/// The delivery queries of one tenant key over HTTP (D227, D289, D294). A query runs <see cref="DeliveryRules"/> first, and
/// gives the error of a rule with no HTTP call (D292). Each request sends the tenant of the key as <c>tenantId</c>. The
/// content is the text of the JSON body, as the server writes it with its content type registry (D290). A content body that
/// is not a JSON object, for example the JSON null, gives <see cref="FailureTypes.SerializationFailed"/>.
/// </summary>
/// <param name="api">The generated client of the routes.</param>
/// <param name="attachments">The client of the route of the download of an attachment.</param>
/// <param name="key">The tenant key, whose tenant each request sends as <c>tenantId</c>.</param>
internal sealed class HttpDeliveryQueries(DeliveryApi api, DeliveryAttachmentApi attachments, TenantKey key) : IDeliveryQueries
{
    private string? Tenant => key.Tenant?.Value;

    public async ValueTask<FailureOr<IReadOnlyList<ChannelStatus>>> GetChannelsAsync(CancellationToken ct) =>
        ApiResults.All(await api.GetChannelsAsync(Tenant, ct).ConfigureAwait(false), static channel => channel.ToStatus());

    public async ValueTask<FailureOr<TrafficReport>> GetTrafficAsync(TrafficQuery query, CancellationToken ct) =>
        DeliveryRules.Check(query) is { } invalid
            ? invalid
            : ApiResults.One(
                await api.GetTrafficAsync(query.CreatedFromUtc, query.CreatedToUtc, query.Status, query.IncludeTest, Tenant, ct).ConfigureAwait(false),
                static report => report.ToReport());

    public async ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> GetReceivedMessagesAsync(InboxQuery query, CancellationToken ct) =>
        DeliveryRules.Check(query) is { } invalid
            ? invalid
            : ApiResults.One(
                await api.GetReceivedMessagesAsync(
                    query.Ids, query.Status, query.Type?.Name, query.CreatedFromUtc, query.CreatedToUtc, query.DueBeforeUtc, query.IncludeTest,
                    query.Limit, CursorTextOf(query.After), Tenant, ct).ConfigureAwait(false),
                static page => PageOf(page, static summary => summary.ToSummary()));

    public async ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> GetOutgoingMessagesAsync(OutboxQuery query, CancellationToken ct) =>
        DeliveryRules.Check(query) is { } invalid
            ? invalid
            : ApiResults.One(
                await api.GetOutgoingMessagesAsync(
                    query.Ids, query.Status, query.Type?.Name, query.Channel?.Name, query.Target?.Kind, query.Target?.Id, query.SourceMessageId,
                    query.CreatedFromUtc, query.CreatedToUtc, query.DueBeforeUtc, query.IncludeTest, query.Limit, CursorTextOf(query.After), Tenant, ct).ConfigureAwait(false),
                static page => PageOf(page, static summary => summary.ToSummary()));

    public async ValueTask<FailureOr<OutgoingMessageDetail>> GetOutgoingMessageAsync(Guid id, CancellationToken ct) =>
        ApiResults.One(await api.GetOutgoingMessageAsync(id, Tenant, ct).ConfigureAwait(false), static detail => detail.ToDetail());

    public async ValueTask<FailureOr<MessageContent>> GetReceivedContentAsync(Guid id, CancellationToken ct) =>
        ContentOf(id, await api.GetReceivedContentAsync(id, Tenant, ct).ConfigureAwait(false));

    public async ValueTask<FailureOr<MessageContent>> GetOutgoingContentAsync(Guid id, CancellationToken ct) =>
        ContentOf(id, await api.GetOutgoingContentAsync(id, Tenant, ct).ConfigureAwait(false));

    public async ValueTask<FailureOr<OutgoingAttachment>> GetOutgoingAttachmentAsync(Guid id, int position, CancellationToken ct) =>
        DeliveryRules.CheckAttachmentPosition(position) is { } invalid
            ? invalid
            : await attachments.GetOutgoingAttachmentAsync(id, position, Tenant, ct).ConfigureAwait(false);

    private static string? CursorTextOf(MessageCursor? cursor) => cursor is { } after ? DeliveryApiRoutes.CursorText(after) : null;

    private static FailureOr<MessageContent> ContentOf(Guid id, FailureOr<JsonElement> body) =>
        body.IsFailure ? body.Failure
        : body.Value.ValueKind != JsonValueKind.Object ? new Failure(FailureTypes.SerializationFailed, $"The content of the message {id} must be a JSON object. It is a JSON {body.Value.ValueKind}.")
        : new MessageContent(id, body.Value.GetRawText());

    /// <summary>Maps a page body. No list, a null item, an item that is not valid, or a cursor text that does not parse gives <see cref="FailureTypes.SerializationFailed"/>.</summary>
    private static FailureOr<MessagePage<T>> PageOf<TBody, T>(MessagePageResponse<TBody> page, Func<TBody, FailureOr<T>> map)
        where TBody : class
    {
        var items = page.Items is null
            ? new Failure(FailureTypes.SerializationFailed, "A page of the response must have a list of items, not null.")
            : ApiResults.All(FailureOr<IReadOnlyList<TBody>>.ForValue(page.Items), map);
        if (items.IsFailure)
        {
            return items.Failure;
        }

        if (page.Next is null)
        {
            return new MessagePage<T>(items.Value, Next: null);
        }

        return DeliveryApiRoutes.TryParseCursor(page.Next, out var next)
            ? new MessagePage<T>(items.Value, next)
            : new Failure(FailureTypes.SerializationFailed, "The cursor next of the response must have the form {CreatedAtUtc}_{Id}.");
    }
}
