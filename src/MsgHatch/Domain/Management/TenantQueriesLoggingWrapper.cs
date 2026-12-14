using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The logging wrapper of the tenant queries (section 4.15, D394), with the events 2925 to 2928. It logs each call with the
/// tenant of its key, the count or the tenant id, or the error, and the duration, and never a display name or a description.
/// </summary>
internal sealed class TenantQueriesLoggingWrapper(
    ITenantQueries inner, TenantKey key, ILogger<TenantQueriesLoggingWrapper> logger, TimeProvider time) : DisposeForwarding(inner), ITenantQueries
{
    private string? Tenant => key.Tenant?.Value;

    public static ITenantQueries Wrap(IServiceProvider tenantServices, TenantKey key, ITenantQueries inner) =>
        new TenantQueriesLoggingWrapper(
            inner, key, Loggers.For<TenantQueriesLoggingWrapper>(tenantServices), tenantServices.GetRequiredService<TimeProvider>());

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TenantPage>> GetTenantsAsync(TenantQuery query, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetTenantsAsync(query, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetTenantsFailed(level, Tenant, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.GetTenantsSucceeded(result.Value.Items.Count, Tenant, elapsedMs);
        }

        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TenantEntry>> GetTenantAsync(TenantId tenant, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.GetTenantAsync(tenant, ct);
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (result.IsFailure)
        {
            var level = FailureLogLevels.For(result.Failure);
            logger.GetTenantFailed(level, tenant.Value, Tenant, elapsedMs, result.Failure.Type.Code, result.Failure.Type.Name, result.Failure.Message);
        }
        else
        {
            logger.GetTenantSucceeded(tenant.Value, result.Value.Revision, Tenant, elapsedMs);
        }

        return result;
    }
}
