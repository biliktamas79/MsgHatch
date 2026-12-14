using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;

namespace MsgHatch.Domain.Outbox;

/// <summary>
/// The logging wrapper of the outbox tenant store of one key (section 4.15). It logs the tenant of its key and the meaningless
/// ids of a call (D37).
/// </summary>
internal sealed class OutboxStoreLoggingWrapper(
    IOutboxStore inner, TenantKey key, ILogger<OutboxStoreLoggingWrapper> logger, TimeProvider time) : DisposeForwarding(inner), IOutboxStore
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> AddAsync(IReadOnlyList<OutgoingMessage> messages, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.AddAsync(messages, ct);
        LogAdd(messages, error, time.GetElapsedTime(started).TotalMilliseconds);
        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> QueryAsync(OutboxQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.QueryAsync(query, ct);
        LogManagement(nameof(QueryAsync), MessageLogIds.Of(query), result.Failure, result.IsFailure ? 0 : result.Value.Items.Count, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<OutgoingMessageHistory?>> GetAsync(Guid id, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetAsync(id, ct);
        LogManagement(nameof(GetAsync), MessageLogIds.Outgoing(id), result.Failure, result.IsFailure || result.Value is null ? 0 : 1, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.CountAsync(query, ct);
        LogManagement(nameof(CountAsync), default, result.Failure, result.IsFailure ? 0 : result.Value.Count, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<int>> RetryAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, int addedTries, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.RetryAsync(ids, nowUtc, addedTries, ct);
        LogManagement(nameof(RetryAsync), MessageLogIds.Outgoing(MessageLogIds.SingleOf(ids)), result.Failure, result.IsFailure ? 0 : result.Value, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<int>> CancelAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.CancelAsync(ids, nowUtc, ct);
        LogManagement(nameof(CancelAsync), MessageLogIds.Outgoing(MessageLogIds.SingleOf(ids)), result.Failure, result.IsFailure ? 0 : result.Value, started);
        return result;
    }

    private void LogManagement(string operation, MessageLogIds ids, Failure? error, int count, long started)
    {
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.TenantManagementSucceeded(
                operation, key.Tenant?.Value, ids.OutgoingMessageId, ids.MessageId, ids.MessageType, ids.Channel, ids.UserId,
                ids.CompanyId, count, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.TenantManagementFailed(
                level, operation, key.Tenant?.Value, ids.OutgoingMessageId, ids.MessageId, ids.MessageType, ids.Channel, ids.UserId,
                ids.CompanyId, elapsedMs, error.Type.Code, error.Type.Name, error.Message, error.Exception);
        }
    }

    /// <summary>Logs the add with the received message, the type, and the flags of the first message. The pipeline adds the messages of one received message.</summary>
    private void LogAdd(IReadOnlyList<OutgoingMessage> messages, Failure? error, double elapsedMs)
    {
        var first = messages.Count > 0 ? messages[0] : null;
        var flags = first?.Flags ?? MessageFlags.None;
        if (error is null)
        {
            logger.AddSucceeded(messages.Count, first?.SourceMessageId, first?.Type.Name, key.Tenant?.Value, flags, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.AddFailed(
                level, messages.Count, first?.SourceMessageId, first?.Type.Name, key.Tenant?.Value, flags, elapsedMs,
                error.Type.Code, error.Type.Name, error.Message, error.Exception);
        }
    }
}
