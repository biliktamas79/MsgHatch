using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The in-process delivery queries and commands of a host with no outbox store, for example an admin host with no role
/// (D230, D385): each call gives <see cref="FailureTypes.NotFound"/>, as the accept of an event does in a host with no inbox
/// store, and the error names the setup method of the API client.
/// </summary>
internal sealed class NoOutboxStoreDelivery : IDeliveryQueries, IDeliveryCommands
{
    private static readonly Failure _notFound = new(
        FailureTypes.NotFound, "No setup method selects an IOutboxStore, so the host has no in-process delivery management. A host with no outbox store must call UseDeliveryApiClient to manage the delivery of another host.");

    public static NoOutboxStoreDelivery Instance { get; } = new();

    public ValueTask<FailureOr<IReadOnlyList<ChannelStatus>>> GetChannelsAsync(CancellationToken ct) => NotFound<IReadOnlyList<ChannelStatus>>();

    public ValueTask<FailureOr<TrafficReport>> GetTrafficAsync(TrafficQuery query, CancellationToken ct) => NotFound<TrafficReport>();

    public ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> GetReceivedMessagesAsync(InboxQuery query, CancellationToken ct) =>
        NotFound<MessagePage<ReceivedMessageSummary>>();

    public ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> GetOutgoingMessagesAsync(OutboxQuery query, CancellationToken ct) =>
        NotFound<MessagePage<OutgoingMessageSummary>>();

    public ValueTask<FailureOr<OutgoingMessageDetail>> GetOutgoingMessageAsync(Guid id, CancellationToken ct) => NotFound<OutgoingMessageDetail>();

    public ValueTask<FailureOr<MessageContent>> GetReceivedContentAsync(Guid id, CancellationToken ct) => NotFound<MessageContent>();

    public ValueTask<FailureOr<MessageContent>> GetOutgoingContentAsync(Guid id, CancellationToken ct) => NotFound<MessageContent>();

    public ValueTask<FailureOr<OutgoingAttachment>> GetOutgoingAttachmentAsync(Guid id, int position, CancellationToken ct) => NotFound<OutgoingAttachment>();

    public ValueTask<Failure?> PauseChannelAsync(ChannelId channel, string? note, CancellationToken ct) => ValueTask.FromResult<Failure?>(_notFound);

    public ValueTask<Failure?> ResumeChannelAsync(ChannelId channel, CancellationToken ct) => ValueTask.FromResult<Failure?>(_notFound);

    public ValueTask<FailureOr<DeliveryActionResult>> RetryReceivedAsync(InboxQuery query, CancellationToken ct) => NotFound<DeliveryActionResult>();

    public ValueTask<FailureOr<DeliveryActionResult>> CancelReceivedAsync(InboxQuery query, CancellationToken ct) => NotFound<DeliveryActionResult>();

    public ValueTask<FailureOr<DeliveryActionResult>> RetryOutgoingAsync(OutboxQuery query, CancellationToken ct) => NotFound<DeliveryActionResult>();

    public ValueTask<FailureOr<DeliveryActionResult>> CancelOutgoingAsync(OutboxQuery query, CancellationToken ct) => NotFound<DeliveryActionResult>();

    public ValueTask<FailureOr<DeletedMessages>> DeleteTestDataAsync(CancellationToken ct) => NotFound<DeletedMessages>();

    public ValueTask<FailureOr<DeletedMessages>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) => NotFound<DeletedMessages>();

    private static ValueTask<FailureOr<T>> NotFound<T>() => ValueTask.FromResult(FailureOr<T>.ForFailure(_notFound));
}
