using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Pipeline;

/// <summary>The logging wrapper of the router of one key (section 4.15). It logs the tenant of its key.</summary>
/// <typeparam name="TEvent">The type of the domain event.</typeparam>
internal sealed class MessageRouterLoggingWrapper<TEvent>(
    IMessageRouter<TEvent> inner, TenantKey key, ILogger<MessageRouterLoggingWrapper<TEvent>> logger, TimeProvider time)
    : IMessageRouter<TEvent>
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<MessageRoute>>> RouteAsync(ReceivedMessage<TEvent> message, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.RouteAsync(message, ct);
        LogRoute(message, result, time.GetElapsedTime(started).TotalMilliseconds);
        return result;
    }

    private void LogRoute(ReceivedMessage<TEvent> message, FailureOr<IReadOnlyList<MessageRoute>> result, double elapsedMs)
    {
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.RouteFailed(
                level, message.Type.Name, message.Delivery.Id, key.Tenant?.Value, message.Flags, elapsedMs,
                result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            var routeCount = result.Value.Count;
            logger.RouteSucceeded(
                message.Type.Name, routeCount, message.Delivery.Id, key.Tenant?.Value, message.Flags, elapsedMs);
        }
    }
}
