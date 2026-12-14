using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Inbox;

/// <summary>The logging wrapper of the inbox dispatch store (section 4.15). It logs the tenant of each message, and never the event.</summary>
internal sealed class InboxDispatchStoreLoggingWrapper(
    IInboxDispatchStore inner, ILogger<InboxDispatchStoreLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(inner), IInboxDispatchStore, IInboxHousekeepingStore, IStoreHealthCheck
{
    private IInboxHousekeepingStore Housekeeping => (IInboxHousekeepingStore)inner;

    private IStoreHealthCheck Health => (IStoreHealthCheck)inner;

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<ClaimResult<ReceivedMessage>>> ClaimDueAsync(
        int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.ClaimDueAsync(maxCount, nowUtc, lease, ct);
        LogClaim(result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> CompleteAsync(ReceivedMessage message, DateTime triedAtUtc, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.CompleteAsync(message, triedAtUtc, ct);
        LogRecord(nameof(CompleteAsync), message, error, time.GetElapsedTime(started).TotalMilliseconds);
        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> FailAsync(
        ReceivedMessage message, string error, DateTime triedAtUtc, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var failure = await inner.FailAsync(message, error, triedAtUtc, nextTryAtUtc, ct);
        LogRecord(nameof(FailAsync), message, failure, time.GetElapsedTime(started).TotalMilliseconds);
        return failure;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.ReleaseAsync(messages, nowUtc, ct);
        LogManagement(nameof(ReleaseAsync), result.Failure, result.IsFailure ? 0 : result.Value, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await Housekeeping.DeleteTestDataAsync(ct);
        LogDeleteTestData(result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await Housekeeping.PurgeAsync(finishedBeforeUtc, maxCount, ct);
        LogManagement(nameof(PurgeAsync), result.Failure, result.IsFailure ? 0 : result.Value, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> CheckHealthAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await Health.CheckHealthAsync(ct);
        LogManagement(nameof(CheckHealthAsync), error, 0, time.GetElapsedTime(started).TotalMilliseconds);
        return error;
    }

    private void LogClaim(FailureOr<ClaimResult<ReceivedMessage>> result, double elapsedMs)
    {
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.ClaimFailed(level, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.ClaimSucceeded(result.Value.Messages.Count, elapsedMs);
        }
    }

    private void LogRecord(string operation, ReceivedMessage message, Failure? error, double elapsedMs)
    {
        if (error is null)
        {
            logger.RecordSucceeded(
                operation, message.Delivery.Id, message.Type.Name, message.Tenant?.Value, message.Flags, elapsedMs);
        }
        else
        {
            var level = error.Type == FailureTypes.Conflict ? LogLevel.Information : FailureLogLevels.For(error);
            logger.RecordFailed(
                level, operation, message.Delivery.Id, message.Type.Name, message.Tenant?.Value, message.Flags,
                elapsedMs, error.Type.Code, error.Type.Name, error.Message, error.Exception);
        }
    }

    private void LogManagement(string operation, Failure? error, int count, double elapsedMs)
    {
        if (error is null)
        {
            logger.ManagementSucceeded(operation, count, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.ManagementFailed(level, operation, elapsedMs, error.Type.Code, error.Type.Name, error.Message, error.Exception);
        }
    }

    private void LogDeleteTestData(FailureOr<int> result, double elapsedMs)
    {
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.DeleteTestDataFailed(level, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.DeleteTestDataSucceeded(result.Value, elapsedMs);
        }
    }
}
