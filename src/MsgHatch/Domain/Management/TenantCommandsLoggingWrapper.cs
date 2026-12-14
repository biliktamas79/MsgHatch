using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The logging wrapper of the tenant commands (section 4.15, D394), with the events 2929 and 2930. It logs each change at
/// the Information level with the operation, the tenant id, the revision, and the tenant of its key, and never a display
/// name or a description.
/// </summary>
internal sealed class TenantCommandsLoggingWrapper(
    ITenantCommands inner, TenantKey key, ILogger<TenantCommandsLoggingWrapper> logger, TimeProvider time) : DisposeForwarding(inner), ITenantCommands
{
    private string? Tenant => key.Tenant?.Value;

    public static ITenantCommands Wrap(IServiceProvider tenantServices, TenantKey key, ITenantCommands inner) =>
        new TenantCommandsLoggingWrapper(
            inner, key, Loggers.For<TenantCommandsLoggingWrapper>(tenantServices), tenantServices.GetRequiredService<TimeProvider>());

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<TenantEntry>> SaveTenantAsync(TenantEntry entry, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var result = await inner.SaveTenantAsync(entry, ct);
        LogChange(nameof(SaveTenantAsync), entry.Tenant.Value, result.IsFailure ? entry.Revision : result.Value.Revision, result.IsFailure ? result.Failure : null, started);
        return result;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> DeleteTenantAsync(TenantId tenant, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        var error = await inner.DeleteTenantAsync(tenant, ct);
        LogChange(nameof(DeleteTenantAsync), tenant.Value, revision: null, error, started);
        return error;
    }

    private void LogChange(string operation, string? tenant, int? revision, Failure? error, long started)
    {
        var elapsedMs = time.GetElapsedTime(started).TotalMilliseconds;
        if (error is null)
        {
            logger.ChangeTenantSucceeded(operation, tenant, revision, Tenant, elapsedMs);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.ChangeTenantFailed(level, operation, tenant, revision, Tenant, elapsedMs, error.Type.Code, error.Type.Name, error.Message);
        }
    }
}
