using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// The tenant source of the tenant registry (D391), which <c>UseStoredTenants</c> selects. It reads the registered store,
/// which <c>UseStoredTenants</c> puts behind the caching wrapper (D412). The list has the ordinal order of the ids, and a
/// lookup reads one entry.
/// </summary>
internal sealed class StoredTenantSource(ITenantRegistryStore store) : ITenantSource
{
    public async ValueTask<FailureOr<IReadOnlyList<TenantId>>> GetTenantsAsync(CancellationToken ct)
    {
        var entries = await store.GetTenantsAsync(ct);
        return entries.IsFailure
            ? entries.Failure!
            : FailureOr<IReadOnlyList<TenantId>>.ForValue([.. entries.Value.Select(static entry => entry.Tenant)]);
    }

    public async ValueTask<FailureOr<bool>> ContainsAsync(TenantId tenant, CancellationToken ct)
    {
        var entry = await store.GetTenantAsync(tenant, ct);
        return entry.IsFailure ? entry.Failure! : entry.Value is not null;
    }
}
