using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Subscriptions.Management;

/// <summary>
/// The logging wrapper of the subscription queries (section 4.15). It logs the tenant of its key, the meaningless ids of the
/// call and of its filters (D37), and counts, and never channel settings.
/// </summary>
internal sealed class SubscriptionQueriesLoggingWrapper(
    ISubscriptionQueries inner, TenantKey key, ILogger<SubscriptionQueriesLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(inner), ISubscriptionQueries
{
    private string? Tenant => key.Tenant?.Value;

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<ChannelDescriptor>>> GetChannelsAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetChannelsAsync(ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetChannelsFailed(level, Tenant, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.GetChannelsSucceeded(result.Value.Count, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<MessageTypeState>>> GetMessageTypesAsync(MessageTypeQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetMessageTypesAsync(query, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetMessageTypesFailed(
                level, query.Type?.Name, query.Company?.Value, query.User?.Value, Tenant, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.GetMessageTypesSucceeded(
                result.Value.Count, query.Type?.Name, query.Company?.Value, query.User?.Value, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<SubscriptionPage>> GetSubscriptionsAsync(SubscriptionQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetSubscriptionsAsync(query, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetSubscriptionsFailed(
                level, query.Type?.Name, query.Company?.Value, query.User?.Value, Tenant, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.GetSubscriptionsSucceeded(
                result.Value.Items.Count, query.Type?.Name, query.Company?.Value, query.User?.Value, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<SubscriptionCount>>> CountSubscriptionsAsync(SubscriptionQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.CountSubscriptionsAsync(query, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.CountSubscriptionsFailed(
                level, query.Type?.Name, query.Company?.Value, query.User?.Value, Tenant, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.CountSubscriptionsSucceeded(
                result.Value.Count, query.Type?.Name, query.Company?.Value, query.User?.Value, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<Subscription>> GetSubscriptionAsync(Guid id, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetSubscriptionAsync(id, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetSubscriptionFailed(
                level, id, Tenant, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            var subscription = result.Value;
            logger.GetSubscriptionSucceeded(
                id, subscription.Type.Name, subscription.Channel?.Name, subscription.Owner.Company?.Value, subscription.Owner.User?.Value,
                Tenant, elapsedMs);
        }

        return result;
    }
}
