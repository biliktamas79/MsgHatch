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
    : IBrokerClient, IDisposable, IAsyncDisposable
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

    /// <summary>Disposes the client when it has <see cref="IDisposable"/>, so the container disposes a client of a host one time (D580).</summary>
    public void Dispose()
    {
        switch (inner)
        {
            case IDisposable disposable:
                disposable.Dispose();
                break;
            case IAsyncDisposable:
                throw new InvalidOperationException(
                    $"The broker client type {inner.GetType().Name} implements only IAsyncDisposable, so the service provider must be disposed with DisposeAsync.");
        }
    }

    /// <summary>Disposes the client with <see cref="IAsyncDisposable"/>, or else with <see cref="IDisposable"/> (D580).</summary>
    /// <returns>A task that completes when the client is disposed.</returns>
    public ValueTask DisposeAsync()
    {
        switch (inner)
        {
            case IAsyncDisposable asyncDisposable:
                return asyncDisposable.DisposeAsync();
            case IDisposable disposable:
                disposable.Dispose();
                break;
        }

        return ValueTask.CompletedTask;
    }
}
