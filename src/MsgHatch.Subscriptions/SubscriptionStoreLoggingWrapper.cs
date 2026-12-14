using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions;

/// <summary>
/// The logging wrapper of a subscription store (section 4.15). It logs the tenant of its key, the meaningless ids of the
/// call and of its subscription (D37), message types, levels, and counts, and never channel settings.
/// </summary>
internal sealed class SubscriptionStoreLoggingWrapper(
    ISubscriptionStore inner, TenantKey key, ILogger<SubscriptionStoreLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(inner), ISubscriptionStore, IUncachedSubscriptionReads
{
    private string? Tenant => key.Tenant?.Value;

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.FindForDeliveryAsync(type, companies, users, ct);
        LogFindForDelivery(result, type, companies, users, started);
        return result;
    }

    /// <summary>Logs as <see cref="FindForDeliveryAsync"/> does, and reads below the caching wrapper when the inner store has one (D559).</summary>
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryUncachedAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = inner is IUncachedSubscriptionReads uncached
            ? await uncached.FindForDeliveryUncachedAsync(type, companies, users, ct)
            : await inner.FindForDeliveryAsync(type, companies, users, ct);
        LogFindForDelivery(result, type, companies, users, started);
        return result;
    }

    private void LogFindForDelivery(
        FailureOr<IReadOnlyList<Subscription>> result, MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, long started)
    {
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.FindForDeliveryFailed(
                level, type.Name, companies.Count, users.Count, Tenant, elapsedMs,
                result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.FindForDeliverySucceeded(result.Value.Count, type.Name, companies.Count, users.Count, Tenant, elapsedMs);
        }
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<SubscriptionPage>> QueryAsync(SubscriptionQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.QueryAsync(query, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.QueryFailed(
                level, query.Type?.Name, query.Company?.Value, query.User?.Value, Tenant, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.QuerySucceeded(query.Type?.Name, query.Company?.Value, query.User?.Value, result.Value.Items.Count, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<SubscriptionCount>>> CountAsync(SubscriptionQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.CountAsync(query, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.CountFailed(
                level, query.Type?.Name, query.Company?.Value, query.User?.Value, Tenant, elapsedMs, result.Failure.Type.Code,
                result.Failure.Type.Name, result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.CountSucceeded(query.Type?.Name, query.Company?.Value, query.User?.Value, result.Value.Count, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<Subscription?>> GetAsync(Guid id, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetAsync(id, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetFailed(
                level, id, Tenant, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name,
                result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            var found = result.Value;
            logger.GetSucceeded(
                id, found?.Type.Name, found?.Channel?.Name, found?.Owner.Company?.Value, found?.Owner.User?.Value, Tenant, found is not null,
                elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> AddAsync(Subscription subscription, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.AddAsync(subscription, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.AddSucceeded(
                subscription.Id, subscription.Type.Name, subscription.Channel?.Name, subscription.Owner.Level,
                subscription.Owner.Company?.Value, subscription.Owner.User?.Value, Tenant, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.AddFailed(
                level, subscription.Id, subscription.Type.Name, subscription.Channel?.Name, subscription.Owner.Level,
                subscription.Owner.Company?.Value, subscription.Owner.User?.Value, Tenant, elapsedMs, error.Type.Code, error.Type.Name,
                error.Message, error.Exception);
        }

        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> UpdateAsync(Subscription subscription, int expectedRevision, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.UpdateAsync(subscription, expectedRevision, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.UpdateSucceeded(
                subscription.Id, subscription.Type.Name, subscription.Channel?.Name, subscription.Owner.Company?.Value,
                subscription.Owner.User?.Value, subscription.Revision, Tenant, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.UpdateFailed(
                level, subscription.Id, subscription.Type.Name, subscription.Channel?.Name, subscription.Owner.Company?.Value,
                subscription.Owner.User?.Value, expectedRevision, Tenant, elapsedMs, error.Type.Code, error.Type.Name, error.Message, error.Exception);
        }

        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> DeleteAsync(Guid id, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.DeleteAsync(id, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.DeleteSucceeded(id, Tenant, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.DeleteFailed(
                level, id, Tenant, elapsedMs, error.Type.Code, error.Type.Name, error.Message, error.Exception);
        }

        return error;
    }
}
