using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.Management;

/// <summary>
/// The logging wrapper of the subscription commands (section 4.15). It logs the tenant of its key, the meaningless ids of the
/// subscription and of its owner (D37), revisions, message types, and levels, and never channel settings.
/// </summary>
internal sealed class SubscriptionCommandsLoggingWrapper(
    ISubscriptionCommands inner, TenantKey key, ILogger<SubscriptionCommandsLoggingWrapper> logger, TimeProvider time)
    : DisposeForwarding(inner), ISubscriptionCommands
{
    private string? Tenant => key.Tenant?.Value;

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<Subscription>> CreateAsync(SubscriptionDraft draft, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.CreateAsync(draft, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.CreateFailed(
                level, draft.Type.Name, draft.Channel?.Name, draft.Owner.Level, draft.Owner.Company?.Value, draft.Owner.User?.Value, Tenant,
                elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.CreateSucceeded(
                result.Value.Id, draft.Type.Name, draft.Channel?.Name, draft.Owner.Level, draft.Owner.Company?.Value, draft.Owner.User?.Value,
                Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<Subscription>> UpdateAsync(Guid id, int expectedRevision, SubscriptionDraft draft, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.UpdateAsync(id, expectedRevision, draft, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.UpdateFailed(
                level, id, draft.Type.Name, draft.Channel?.Name, draft.Owner.Company?.Value, draft.Owner.User?.Value, expectedRevision, Tenant,
                elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.UpdateSucceeded(
                id, draft.Type.Name, draft.Channel?.Name, draft.Owner.Company?.Value, draft.Owner.User?.Value, result.Value.Revision, Tenant,
                elapsedMs);
        }

        return result;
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
            logger.DeleteFailed(level, id, Tenant, elapsedMs, error.Type.Code, error.Type.Name, error.Message);
        }

        return error;
    }
}
