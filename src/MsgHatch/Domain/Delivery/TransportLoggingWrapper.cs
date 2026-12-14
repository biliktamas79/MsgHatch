using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Delivery;

/// <summary>
/// The logging wrapper of a transport (section 4.15). It logs the ids of the message, and never the envelope or
/// the redirect address.
/// </summary>
internal sealed class TransportLoggingWrapper(ITransport inner, ILogger<TransportLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(inner), ITransport
{
    public ChannelId Channel => inner.Channel;

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<PublishReceipt>> SendAsync(OutgoingMessage message, string? redirectTo, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.SendAsync(message, redirectTo, ct);
        LogSend(message, result, time.GetElapsedTime(started).TotalMilliseconds);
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

    private void LogSend(OutgoingMessage message, FailureOr<PublishReceipt> result, double elapsedMs)
    {
        var target = TargetLogIds.Of(message.Target);
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.SendFailed(
                level, message.Delivery.Id, message.SourceMessageId, message.Type.Name, message.Channel.Name, message.Tenant?.Value,
                target.UserId, target.CompanyId, message.Flags, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.SendSucceeded(
                message.Delivery.Id, message.SourceMessageId, message.Type.Name, message.Channel.Name, message.Tenant?.Value,
                target.UserId, target.CompanyId, message.Flags, elapsedMs);
        }
    }

    private void LogCheckHealth(Failure? error, double elapsedMs)
    {
        if (error is null)
        {
            logger.CheckHealthSucceeded(Channel.Name, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.CheckHealthFailed(level, Channel.Name, elapsedMs, error.Type.Code, error.Type.Name, error.Message);
        }
    }
}
