using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// The logging wrapper of the tenant registry store (section 4.15), with the events 2919 to 2924. It logs the tenant id and
/// the revision of an entry, and never its display name or its description.
/// </summary>
internal sealed class TenantRegistryStoreLoggingWrapper(
    ITenantRegistryStore inner, ILogger<TenantRegistryStoreLoggingWrapper> logger, TimeProvider time) : DisposeForwarding(inner), ITenantRegistryStore
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<TenantEntry>>> GetTenantsAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetTenantsAsync(ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.TenantRegistryReadFailed(level, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.TenantRegistryRead(result.Value.Count, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TenantEntry?>> GetTenantAsync(TenantId tenant, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetTenantAsync(tenant, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.TenantRegistryLookupFailed(
                level, tenant.Value, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message, result.Failure.Exception);
        }
        else
        {
            logger.TenantRegistryLookedUp(tenant.Value, result.Value is not null, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> SaveTenantAsync(TenantEntry entry, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.SaveTenantAsync(entry, ct);
        LogChange(nameof(SaveTenantAsync), entry.Tenant, entry.Revision, error, started);
        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> DeleteTenantAsync(TenantId tenant, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.DeleteTenantAsync(tenant, ct);
        LogChange(nameof(DeleteTenantAsync), tenant, revision: null, error, started);
        return error;
    }

    private void LogChange(string operation, TenantId tenant, int? revision, Failure? error, long started)
    {
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.TenantRegistryChanged(operation, tenant.Value, revision, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.TenantRegistryChangeFailed(
                level, operation, tenant.Value, revision, elapsedMs, error.Type.Code, error.Type.Name, error.Message, error.Exception);
        }
    }
}
