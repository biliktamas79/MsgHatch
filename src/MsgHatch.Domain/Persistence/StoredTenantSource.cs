using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// The tenant source of the tenant registry (D391), which <c>UseStoredTenants</c> selects. It reads the store for each call
/// with no cache, so a new tenant counts at once. The list has the ordinal order of the ids, and a lookup reads one entry by
/// its key in the storage.
/// </summary>
internal sealed class StoredTenantSource(ITenantRegistryStore store) : ITenantSource
{
    public async ValueTask<ErrorOr<IReadOnlyList<TenantId>>> GetTenantsAsync(CancellationToken ct)
    {
        var entries = await store.GetTenantsAsync(ct);
        return entries.IsError
            ? entries.Error!
            : ErrorOr<IReadOnlyList<TenantId>>.ForValue([.. entries.Value.Select(static entry => entry.Tenant)]);
    }

    public async ValueTask<ErrorOr<bool>> ContainsAsync(TenantId tenant, CancellationToken ct)
    {
        var entry = await store.GetTenantAsync(tenant, ct);
        return entry.IsError ? entry.Error! : entry.Value is not null;
    }
}
