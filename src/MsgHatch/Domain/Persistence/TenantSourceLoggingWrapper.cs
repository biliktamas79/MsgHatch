using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// The logging wrapper of the tenant source (section 4.15). It logs the number of tenants of a list with no tenant id, and the
/// tenant id and the result of a lookup. It forwards <see cref="ContainsAsync"/>, so the lookup of the inner source runs, not
/// the default of the interface.
/// </summary>
internal sealed class TenantSourceLoggingWrapper(
    ITenantSource inner, ILogger<TenantSourceLoggingWrapper> logger, TimeProvider time) : DisposeForwarding(inner), ITenantSource
{
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<TenantId>>> GetTenantsAsync(CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetTenantsAsync(ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.TenantsReadFailed(level, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.TenantsRead(result.Value.Count, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<bool>> ContainsAsync(TenantId tenant, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.ContainsAsync(tenant, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.TenantLookupFailed(level, tenant.Value, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.TenantLookedUp(tenant.Value, result.Value, elapsedMs);
        }

        return result;
    }
}
