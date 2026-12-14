using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Outbox;

/// <summary>
/// The logging wrapper of the outbox dispatcher (section 4.15). It logs the start and the stop of the loops at the
/// Information level. The wrappers of the store and the transports log each claim and each send.
/// </summary>
internal sealed class OutboxDispatcherLoggingWrapper(
    IOutboxDispatcher inner, ILogger<OutboxDispatcherLoggingWrapper> logger, TimeProvider time) : DisposeForwarding(inner), IOutboxDispatcher
{
    public async ValueTask RunAsync(CancellationToken ct)
    {
        logger.DispatcherStarted();
        await inner.RunAsync(ct);
        logger.DispatcherStopped();
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<DispatchSummary>> DispatchPendingAsync(int batchSize, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.DispatchPendingAsync(batchSize, ct);
        LogDispatchPending(result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    private void LogDispatchPending(FailureOr<DispatchSummary> result, double elapsedMs)
    {
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.DispatchPendingFailed(level, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            var summary = result.Value;
            logger.DispatchPendingSucceeded(summary.Claimed, summary.Succeeded, summary.Retried, summary.Failed, elapsedMs);
        }
    }
}
