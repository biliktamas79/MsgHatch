using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The in-process delivery queries and commands of a host with no outbox store, for example an admin host with no role
/// (D230, D385): each call gives <see cref="Errors.NotFound"/>, as the accept of an event does in a host with no inbox
/// store, and the error names the setup method of the API client.
/// </summary>
internal sealed class NoOutboxStoreDelivery : IDeliveryQueries, IDeliveryCommands
{
    private static readonly Error _notFound = new(
        Errors.NotFound, "No setup method selects an IOutboxStore, so the host has no in-process delivery management. A host with no outbox store must call UseDeliveryApiClient to manage the delivery of another host.");

    public static NoOutboxStoreDelivery Instance { get; } = new();

    public ValueTask<ErrorOr<IReadOnlyList<ChannelStatus>>> GetChannelsAsync(CancellationToken ct) => NotFound<IReadOnlyList<ChannelStatus>>();

    public ValueTask<ErrorOr<TrafficReport>> GetTrafficAsync(TrafficQuery query, CancellationToken ct) => NotFound<TrafficReport>();

    public ValueTask<ErrorOr<MessagePage<ReceivedMessageSummary>>> GetReceivedMessagesAsync(InboxQuery query, CancellationToken ct) =>
        NotFound<MessagePage<ReceivedMessageSummary>>();

    public ValueTask<ErrorOr<MessagePage<OutgoingMessageSummary>>> GetOutgoingMessagesAsync(OutboxQuery query, CancellationToken ct) =>
        NotFound<MessagePage<OutgoingMessageSummary>>();

    public ValueTask<ErrorOr<OutgoingMessageDetail>> GetOutgoingMessageAsync(Guid id, CancellationToken ct) => NotFound<OutgoingMessageDetail>();

    public ValueTask<ErrorOr<MessageContent>> GetReceivedContentAsync(Guid id, CancellationToken ct) => NotFound<MessageContent>();

    public ValueTask<ErrorOr<MessageContent>> GetOutgoingContentAsync(Guid id, CancellationToken ct) => NotFound<MessageContent>();

    public ValueTask<Error?> PauseChannelAsync(ChannelId channel, string? note, CancellationToken ct) => ValueTask.FromResult<Error?>(_notFound);

    public ValueTask<Error?> ResumeChannelAsync(ChannelId channel, CancellationToken ct) => ValueTask.FromResult<Error?>(_notFound);

    public ValueTask<ErrorOr<DeliveryActionResult>> RetryReceivedAsync(InboxQuery query, CancellationToken ct) => NotFound<DeliveryActionResult>();

    public ValueTask<ErrorOr<DeliveryActionResult>> CancelReceivedAsync(InboxQuery query, CancellationToken ct) => NotFound<DeliveryActionResult>();

    public ValueTask<ErrorOr<DeliveryActionResult>> RetryOutgoingAsync(OutboxQuery query, CancellationToken ct) => NotFound<DeliveryActionResult>();

    public ValueTask<ErrorOr<DeliveryActionResult>> CancelOutgoingAsync(OutboxQuery query, CancellationToken ct) => NotFound<DeliveryActionResult>();

    public ValueTask<ErrorOr<DeletedMessages>> DeleteTestDataAsync(CancellationToken ct) => NotFound<DeletedMessages>();

    public ValueTask<ErrorOr<DeletedMessages>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) => NotFound<DeletedMessages>();

    private static ValueTask<ErrorOr<T>> NotFound<T>() => ValueTask.FromResult(ErrorOr<T>.ForError(_notFound));
}
