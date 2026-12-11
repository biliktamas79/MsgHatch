using System.Text.Json;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;
using MsgHatch.Http;

namespace MsgHatch.Api.Client;

/// <summary>
/// The routes of the three route groups of the delivery API under one prefix (section 4.19, D291, D294, D475). The generator writes
/// <c>DeliveryApi</c>, which sends each call and gives each failure as a <see cref="Failure"/> (D233, D236). The name of each
/// query value is a name of <c>DeliveryApiRoutes.Query</c>. The routes that act on all tenants take no <c>tenantId</c>.
/// </summary>
[HttpApi(typeof(DeliveryRequestJson), typeof(DeliveryResponseJson))]
internal interface IDeliveryApi
{
    [HttpCall("GET", DeliveryApiRoutes.Channels)]
    Task<FailureOr<IReadOnlyList<ChannelStatusResponse>>> GetChannelsAsync(string? tenantId, CancellationToken ct);

    [HttpCall("POST", DeliveryApiRoutes.ChannelPause)]
    Task<Failure?> PauseChannelAsync(string channel, [HttpBody] PauseRequest body, CancellationToken ct);

    [HttpCall("POST", DeliveryApiRoutes.ChannelResume)]
    Task<Failure?> ResumeChannelAsync(string channel, CancellationToken ct);

    [HttpCall("GET", DeliveryApiRoutes.Traffic)]
    Task<FailureOr<TrafficReportResponse>> GetTrafficAsync(
        DateTime? createdFromUtc, DateTime? createdToUtc, DeliveryStatus? status, bool includeTest, string? tenantId, CancellationToken ct);

    [HttpCall("GET", DeliveryApiRoutes.Inbox)]
    Task<FailureOr<MessagePageResponse<ReceivedMessageSummaryResponse>>> GetReceivedMessagesAsync(
        IReadOnlyList<Guid>? ids, DeliveryStatus? status, string? messageType, DateTime? createdFromUtc, DateTime? createdToUtc, DateTime? dueBeforeUtc,
        bool includeTest, int limit, string? after, string? tenantId, CancellationToken ct);

    [HttpCall("POST", DeliveryApiRoutes.InboxRetry)]
    Task<FailureOr<DeliveryActionResponse>> RetryReceivedAsync([HttpBody] InboxFilterRequest body, string? tenantId, CancellationToken ct);

    [HttpCall("POST", DeliveryApiRoutes.InboxCancel)]
    Task<FailureOr<DeliveryActionResponse>> CancelReceivedAsync([HttpBody] InboxFilterRequest body, string? tenantId, CancellationToken ct);

    [HttpCall("GET", DeliveryApiRoutes.Outbox)]
    Task<FailureOr<MessagePageResponse<OutgoingMessageSummaryResponse>>> GetOutgoingMessagesAsync(
        IReadOnlyList<Guid>? ids, DeliveryStatus? status, string? messageType, string? channel, DeliveryTargetKind? targetKind, string? targetId,
        Guid? sourceMessageId, DateTime? createdFromUtc, DateTime? createdToUtc, DateTime? dueBeforeUtc, bool includeTest, int limit, string? after,
        string? tenantId, CancellationToken ct);

    [HttpCall("GET", DeliveryApiRoutes.OutgoingMessage)]
    Task<FailureOr<OutgoingMessageDetailResponse>> GetOutgoingMessageAsync(Guid id, string? tenantId, CancellationToken ct);

    [HttpCall("POST", DeliveryApiRoutes.OutboxRetry)]
    Task<FailureOr<DeliveryActionResponse>> RetryOutgoingAsync([HttpBody] OutboxFilterRequest body, string? tenantId, CancellationToken ct);

    [HttpCall("POST", DeliveryApiRoutes.OutboxCancel)]
    Task<FailureOr<DeliveryActionResponse>> CancelOutgoingAsync([HttpBody] OutboxFilterRequest body, string? tenantId, CancellationToken ct);

    [HttpCall("POST", DeliveryApiRoutes.Purge)]
    Task<FailureOr<DeletedMessagesResponse>> PurgeAsync([HttpBody] PurgeRequest body, CancellationToken ct);

    [HttpCall("DELETE", DeliveryApiRoutes.TestData)]
    Task<FailureOr<DeletedMessagesResponse>> DeleteTestDataAsync(CancellationToken ct);

    [HttpCall("GET", DeliveryApiRoutes.ReceivedContent)]
    Task<FailureOr<JsonElement>> GetReceivedContentAsync(Guid id, string? tenantId, CancellationToken ct);

    [HttpCall("GET", DeliveryApiRoutes.OutgoingContent)]
    Task<FailureOr<JsonElement>> GetOutgoingContentAsync(Guid id, string? tenantId, CancellationToken ct);
}
