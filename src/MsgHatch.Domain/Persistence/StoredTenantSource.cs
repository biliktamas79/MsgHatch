using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// The tenant source of the tenant registry (D391), which <c>UseStoredTenants</c> selects. It reads the tenants through the
/// cache of D403: the list in the ordinal order of the ids, read again after the refresh interval, and a lookup by the key in
/// the store for a tenant that the list does not have, so a new tenant counts at once.
/// </summary>
internal sealed class StoredTenantSource(ITenantRegistryStore store, TenantRegistryCache cache) : ITenantSource
{
    public ValueTask<ErrorOr<IReadOnlyList<TenantId>>> GetTenantsAsync(CancellationToken ct) => cache.GetTenantsAsync(store, ct);

    public ValueTask<ErrorOr<bool>> ContainsAsync(TenantId tenant, CancellationToken ct) => cache.ContainsAsync(store, tenant, ct);
}
