using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The logging wrapper of an email client (section 4.15). It logs the outgoing message id, and never an address, the
/// subject, or a body of the email.
/// </summary>
internal sealed class EmailClientLoggingWrapper(IEmailClient inner, ILogger<EmailClientLoggingWrapper> logger, TimeProvider time)
    : IEmailClient, IDisposable, IAsyncDisposable
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<PublishReceipt>> SendAsync(Guid messageId, EmailMessage message, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.SendAsync(messageId, message, ct);
        LogSend(messageId, result, time.GetElapsedTime(started).TotalMilliseconds);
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

    private void LogSend(Guid messageId, FailureOr<PublishReceipt> result, double elapsedMs)
    {
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.SendFailed(
                level, messageId, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.SendSucceeded(messageId, elapsedMs);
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
                    $"The email client type {inner.GetType().Name} implements only IAsyncDisposable, so the service provider must be disposed with DisposeAsync.");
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
