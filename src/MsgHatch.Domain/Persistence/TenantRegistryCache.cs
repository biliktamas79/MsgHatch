using Microsoft.Extensions.Options;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// The cache of the stored tenants of <c>UseStoredTenants</c> (D412): the list of the tenants in the ordinal order of the ids,
/// read one time and again after <see cref="TenantRegistryOptions.RefreshInterval"/>. A tenant that the list does not have
/// makes a lookup by its key in the store, and a found tenant joins the list, so a new tenant counts at once. A save and a
/// delete through the store of this process change the list at once. An error of the store is not cached.
/// </summary>
// ponytail: a refresh interval in each process, a change signal if a delete must reach all processes at once
internal sealed class TenantRegistryCache(IOptions<TenantRegistryOptions> options, TimeProvider time)
{
    private readonly Lock _lock = new();
    private volatile Snapshot? _snapshot;

    public async ValueTask<ErrorOr<IReadOnlyList<TenantId>>> GetTenantsAsync(ITenantRegistryStore store, CancellationToken ct)
    {
        var snapshot = await CurrentAsync(store, ct);
        return snapshot.IsError ? snapshot.Error! : ErrorOr<IReadOnlyList<TenantId>>.ForValue(snapshot.Value.Ids);
    }

    public async ValueTask<ErrorOr<bool>> ContainsAsync(ITenantRegistryStore store, TenantId tenant, CancellationToken ct)
    {
        var snapshot = await CurrentAsync(store, ct);
        if (snapshot.IsError)
        {
            return snapshot.Error!;
        }

        if (snapshot.Value.Set.Contains(tenant))
        {
            return true;
        }

        var entry = await store.GetTenantAsync(tenant, ct);
        if (entry.IsError)
        {
            return entry.Error!;
        }

        if (entry.Value is null)
        {
            return false;
        }

        Saved(tenant);
        return true;
    }

    /// <summary>Adds a saved tenant to the list, when the cache has a list.</summary>
    public void Saved(TenantId tenant) => Change(snapshot => snapshot.Set.Contains(tenant) ? snapshot : snapshot.With(tenant));

    /// <summary>Removes a deleted tenant from the list, when the cache has a list.</summary>
    public void Deleted(TenantId tenant) => Change(snapshot => snapshot.Set.Contains(tenant) ? snapshot.Without(tenant) : snapshot);

    private async ValueTask<ErrorOr<Snapshot>> CurrentAsync(ITenantRegistryStore store, CancellationToken ct)
    {
        var snapshot = _snapshot;
        if (snapshot is not null && time.GetUtcNow() - snapshot.ReadAt < options.Value.RefreshInterval)
        {
            return snapshot;
        }

        var readAt = time.GetUtcNow();
        var entries = await store.GetTenantsAsync(ct);
        if (entries.IsError)
        {
            return entries.Error!;
        }

        var read = Snapshot.Of([.. entries.Value.Select(static entry => entry.Tenant)], readAt);
        lock (_lock)
        {
            _snapshot = read;
        }

        return read;
    }

    private void Change(Func<Snapshot, Snapshot> change)
    {
        lock (_lock)
        {
            if (_snapshot is { } snapshot)
            {
                _snapshot = change(snapshot);
            }
        }
    }

    private sealed record Snapshot(TenantId[] Ids, HashSet<TenantId> Set, DateTimeOffset ReadAt)
    {
        public static Snapshot Of(TenantId[] ids, DateTimeOffset readAt) => new(ids, [.. ids], readAt);

        public Snapshot With(TenantId tenant) =>
            Of([.. Ids.Append(tenant).OrderBy(static id => id.Value, StringComparer.Ordinal)], ReadAt);

        public Snapshot Without(TenantId tenant) => Of([.. Ids.Where(id => id != tenant)], ReadAt);
    }
}

/// <summary>
/// The store of <c>UseTenantRegistryStore</c> with the cache of <c>UseStoredTenants</c> (D412): it forwards each call, and
/// tells the cache each successful save and delete, so the cache of this process changes at once.
/// </summary>
internal sealed class CachingTenantRegistryStore(ITenantRegistryStore inner, TenantRegistryCache cache) : ITenantRegistryStore
{
    public ValueTask<ErrorOr<IReadOnlyList<TenantEntry>>> GetTenantsAsync(CancellationToken ct) => inner.GetTenantsAsync(ct);

    public ValueTask<ErrorOr<TenantEntry?>> GetTenantAsync(TenantId tenant, CancellationToken ct) => inner.GetTenantAsync(tenant, ct);

    public async ValueTask<Error?> SaveTenantAsync(TenantEntry entry, CancellationToken ct)
    {
        var error = await inner.SaveTenantAsync(entry, ct);
        if (error is null)
        {
            cache.Saved(entry.Tenant);
        }

        return error;
    }

    public async ValueTask<Error?> DeleteTenantAsync(TenantId tenant, CancellationToken ct)
    {
        var error = await inner.DeleteTenantAsync(tenant, ct);
        if (error is null)
        {
            cache.Deleted(tenant);
        }

        return error;
    }
}
