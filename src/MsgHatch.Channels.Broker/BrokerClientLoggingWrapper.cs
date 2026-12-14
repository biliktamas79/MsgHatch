using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Broker;

/// <summary>
/// The logging wrapper of a broker client (section 4.15). It logs the outgoing message id and its tenant (D37), and never the
/// payload or a header value.
/// </summary>
internal sealed class BrokerClientLoggingWrapper(IBrokerClient inner, ILogger<BrokerClientLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(inner), IBrokerClient
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<PublishReceipt>> PublishAsync(BrokerPublish publish, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.PublishAsync(publish, ct);
        LogPublish(publish.MessageId, publish.Tenant?.Value, result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> CheckHealthAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.CheckHealthAsync(ct);
        LogCheckHealth(error, time.GetElapsedTime(started).TotalMilliseconds);
        return error;
    }

    private void LogPublish(Guid messageId, string? tenant, FailureOr<PublishReceipt> result, double elapsedMs)
    {
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.PublishFailed(
                level, messageId, tenant, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.PublishSucceeded(messageId, tenant, elapsedMs);
        }
    }

    private void LogCheckHealth(Failure? error, double elapsedMs)
    {
        if (error is null)
        {
            logger.CheckHealthSucceeded(elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.CheckHealthFailed(level, elapsedMs, error.Type.Code, error.Type.Name, error.Message);
        }
    }
}
