using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Domain.Caching;

/// <summary>
/// The caching wrapper of the tenant registry store (D412), inside its logging wrapper (section 4.15). A read of the list
/// reads the cache first, and on a miss reads the store and sets the list. A lookup of one tenant searches the cached list.
/// A tenant that the list does not have makes a lookup in the store, and a found tenant removes the list, so the next read
/// loads the new tenant. A save and a delete go to the store and then remove the list, also after an error, because a
/// <see cref="FailureTypes.Conflict"/> shows that the cached list is old.
/// </summary>
internal sealed class TenantRegistryStoreCachingWrapper(ITenantRegistryStore inner, TenantCache cache) : DisposeForwarding(inner), ITenantRegistryStore
{
    public async ValueTask<FailureOr<IReadOnlyList<TenantEntry>>> GetTenantsAsync(CancellationToken ct)
    {
        if (await cache.TryGetAsync(ct) is { } cached)
        {
            return FailureOr<IReadOnlyList<TenantEntry>>.ForValue(cached);
        }

        var generation = cache.Generation;
        var stored = await inner.GetTenantsAsync(ct);
        if (!stored.IsFailure)
        {
            await cache.SetAsync(stored.Value, generation, ct);
        }

        return stored;
    }

    public async ValueTask<FailureOr<TenantEntry?>> GetTenantAsync(TenantId tenant, CancellationToken ct)
    {
        var tenants = await GetTenantsAsync(ct);
        if (tenants.IsFailure)
        {
            return tenants.Failure!;
        }

        if (InOrdinalOrder(tenants.Value, tenant) is { } cached)
        {
            cache.LookedUp(tenant, "cached");
            return cached;
        }

        var stored = await inner.GetTenantAsync(tenant, ct);
        if (!stored.IsFailure)
        {
            cache.LookedUp(tenant, stored.Value is null ? "unknown" : "stored");
        }

        if (!stored.IsFailure && stored.Value is not null)
        {
            await cache.ChangedAsync(tenant);
        }

        return stored;
    }

    public async ValueTask<Failure?> SaveTenantAsync(TenantEntry entry, CancellationToken ct)
    {
        try
        {
            return await inner.SaveTenantAsync(entry, ct);
        }
        finally
        {
            await cache.ChangedAsync(entry.Tenant);
        }
    }

    public async ValueTask<Failure?> DeleteTenantAsync(TenantId tenant, CancellationToken ct)
    {
        try
        {
            return await inner.DeleteTenantAsync(tenant, ct);
        }
        finally
        {
            await cache.ChangedAsync(tenant);
        }
    }

    /// <summary>Finds a tenant with a binary search, because the store gives the list in the ordinal order of the ids (D391).</summary>
    private static TenantEntry? InOrdinalOrder(IReadOnlyList<TenantEntry> tenants, TenantId tenant)
    {
        var (low, high) = (0, tenants.Count - 1);
        while (low <= high)
        {
            var middle = low + ((high - low) / 2);
            var order = string.CompareOrdinal(tenants[middle].Tenant.Value, tenant.Value);
            if (order == 0)
            {
                return tenants[middle];
            }

            (low, high) = order < 0 ? (middle + 1, high) : (low, middle - 1);
        }

        return null;
    }
}
