using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The logging wrapper of the delivery queries of one key (section 4.15, D289). It logs each call with the event ids of the
/// delivery management: the count at the Debug level, or the error, with the meaningless ids of the call (D37). It never logs
/// an event, an envelope, an address, or the JSON text of a content or a trace.
/// </summary>
internal sealed class DeliveryQueriesLoggingWrapper(
    IDeliveryQueries inner, TenantKey key, ILogger<DeliveryQueriesLoggingWrapper> logger, TimeProvider time) : DisposeForwarding(inner), IDeliveryQueries
{
    public static IDeliveryQueries Wrap(IServiceProvider tenantServices, TenantKey key, IDeliveryQueries inner) =>
        new DeliveryQueriesLoggingWrapper(
            inner, key, Loggers.For<DeliveryQueriesLoggingWrapper>(tenantServices), tenantServices.GetRequiredService<TimeProvider>());

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<ChannelStatus>>> GetChannelsAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetChannelsAsync(ct);
        LogRead(nameof(GetChannelsAsync), default, result.Failure, result.IsFailure ? 0 : result.Value.Count, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TrafficReport>> GetTrafficAsync(TrafficQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetTrafficAsync(query, ct);
        LogRead(nameof(GetTrafficAsync), default, result.Failure, result.IsFailure ? 0 : result.Value.Inbox.Count + result.Value.Outbox.Count, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> GetReceivedMessagesAsync(InboxQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetReceivedMessagesAsync(query, ct);
        LogRead(nameof(GetReceivedMessagesAsync), MessageLogIds.Of(query), result.Failure, result.IsFailure ? 0 : result.Value.Items.Count, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> GetOutgoingMessagesAsync(OutboxQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetOutgoingMessagesAsync(query, ct);
        LogRead(nameof(GetOutgoingMessagesAsync), MessageLogIds.Of(query), result.Failure, result.IsFailure ? 0 : result.Value.Items.Count, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<OutgoingMessageDetail>> GetOutgoingMessageAsync(Guid id, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetOutgoingMessageAsync(id, ct);
        LogRead(nameof(GetOutgoingMessageAsync), MessageLogIds.Outgoing(id), result.Failure, result.IsFailure ? 0 : 1, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<MessageContent>> GetReceivedContentAsync(Guid id, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetReceivedContentAsync(id, ct);
        LogRead(nameof(GetReceivedContentAsync), MessageLogIds.Received(id), result.Failure, result.IsFailure ? 0 : 1, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<MessageContent>> GetOutgoingContentAsync(Guid id, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetOutgoingContentAsync(id, ct);
        LogRead(nameof(GetOutgoingContentAsync), MessageLogIds.Outgoing(id), result.Failure, result.IsFailure ? 0 : 1, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<OutgoingAttachment>> GetOutgoingAttachmentAsync(Guid id, int position, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetOutgoingAttachmentAsync(id, position, ct);
        LogRead(nameof(GetOutgoingAttachmentAsync), MessageLogIds.Outgoing(id), result.Failure, result.IsFailure ? 0 : 1, started);
        return result;
    }

    private void LogRead(string operation, MessageLogIds ids, Failure? error, int count, long started)
    {
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.ReadSucceeded(
                operation, key.Tenant?.Value, ids.OutgoingMessageId, ids.MessageId, ids.MessageType, ids.Channel, ids.UserId,
                ids.CompanyId, count, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.OperationFailed(
                level, operation, key.Tenant?.Value, ids.OutgoingMessageId, ids.MessageId, ids.MessageType, ids.Channel, ids.UserId,
                ids.CompanyId, elapsedMs, error.Type.Code, error.Type.Name, error.Message);
        }
    }
}
