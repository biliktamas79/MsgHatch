using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The queries of the delivery management for a UI of the traffic and the history (section 4.19, D107, D289). It is a tenant
/// service: its message members read the tenant stores of its key, and <see cref="GetChannelsAsync"/> gives the channels of
/// all tenants, because a channel is global (D106). A member returns a <see cref="Failure"/> for a failure, and does not
/// throw: <see cref="FailureTypes.ValidationFailed"/> for a query that breaks <see cref="DeliveryRules"/>, and
/// <see cref="FailureTypes.NotFound"/> for an unknown id. A caller must not await one returned <see cref="ValueTask{TResult}"/>
/// two times.
/// </summary>
public interface IDeliveryQueries
{
    /// <summary>Gives the state of each registered channel in all tenants: its down state, and its pending real and test messages (D164).</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>One state for each registered channel, or the error.</returns>
    ValueTask<FailureOr<IReadOnlyList<ChannelStatus>>> GetChannelsAsync(CancellationToken ct);

    /// <summary>Counts the received and the outgoing messages of the tenant (D164). With no inbox store, the inbox counts are empty.</summary>
    /// <param name="query">The filters.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The counts, or the error.</returns>
    ValueTask<FailureOr<TrafficReport>> GetTrafficAsync(TrafficQuery query, CancellationToken ct);

    /// <summary>Gives a page of the received messages of the tenant, newest first. With no inbox store, the page is empty.</summary>
    /// <param name="query">The filters, the limit, and the cursor.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The page, or the error.</returns>
    ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> GetReceivedMessagesAsync(InboxQuery query, CancellationToken ct);

    /// <summary>Gives a page of the outgoing messages of the tenant, newest first.</summary>
    /// <param name="query">The filters, the limit, and the cursor.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The page, or the error.</returns>
    ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> GetOutgoingMessagesAsync(OutboxQuery query, CancellationToken ct);

    /// <summary>
    /// Gives the summary, the route trace as JSON text, and all publish tries of an outgoing message of the tenant, with no
    /// envelope (D290).
    /// </summary>
    /// <param name="id">The id of the message.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The detail, or the error.</returns>
    ValueTask<FailureOr<OutgoingMessageDetail>> GetOutgoingMessageAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Gives a whole received message of the tenant with its event as the JSON text of <c>MsgHatchJson</c> (D109, D290). With
    /// no inbox store, each id gives <see cref="FailureTypes.NotFound"/>.
    /// </summary>
    /// <param name="id">The id of the message.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The content, or the error.</returns>
    ValueTask<FailureOr<MessageContent>> GetReceivedContentAsync(Guid id, CancellationToken ct);

    /// <summary>Gives a whole outgoing message of the tenant with its envelope as the JSON text of <c>MsgHatchJson</c> (D109, D290).</summary>
    /// <param name="id">The id of the message.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The content, or the error.</returns>
    ValueTask<FailureOr<MessageContent>> GetOutgoingContentAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Gives one attachment file of an outgoing message of the tenant (D617): its file name, its content type, and the stream
    /// of its bytes from the attachment store. The caller disposes the stream.
    /// </summary>
    /// <param name="id">The id of the message.</param>
    /// <param name="position">The position of the file in the attachments of the message, from 0.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The file, <see cref="FailureTypes.ValidationFailed"/> for a negative position, <see cref="FailureTypes.NotFound"/> for an
    /// unknown message, an unknown position, or a file that the purge deleted, or the error of the store.
    /// </returns>
    ValueTask<FailureOr<OutgoingAttachment>> GetOutgoingAttachmentAsync(Guid id, int position, CancellationToken ct);
}
