using Microsoft.Extensions.Caching.Hybrid;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Caching.Hybrid;

/// <summary>
/// The tenant cache backend on <see cref="HybridCache"/> (D412, D413). It keeps each list in a
/// <see cref="HybridCacheTenantListEntry"/>, which a distributed level of HybridCache stores in the format of the cached tenants.
/// The key of each entry ends with the version of that format. Each exception of HybridCache becomes an
/// <see cref="Failure"/>. It is thread-safe.
/// </summary>
/// <param name="cache">The HybridCache of the host.</param>
internal sealed class HybridCacheTenantBackend(HybridCache cache) : ITenantCacheBackend
{
    private static readonly HybridCacheEntryOptions _readOnly = new()
    {
        Flags = HybridCacheEntryFlags.DisableLocalCacheWrite | HybridCacheEntryFlags.DisableDistributedCacheWrite,
    };

    /// <inheritdoc />
    public async ValueTask<FailureOr<IReadOnlyList<TenantEntry>?>> TryGetTenantListAsync(string key, CancellationToken ct)
    {
        try
        {
            var entry = await cache.GetOrCreateAsync(TenantCacheFormat.KeyOf(key), static _ => ValueTask.FromResult<HybridCacheTenantListEntry?>(null), _readOnly, null, ct);
            return FailureOr<IReadOnlyList<TenantEntry>?>.ForValue(entry?.Tenants);
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    /// <inheritdoc />
    public async ValueTask<Failure?> SetTenantListAsync(string key, IReadOnlyList<TenantEntry> tenants, TimeSpan expiration, CancellationToken ct)
    {
        try
        {
            await cache.SetAsync(TenantCacheFormat.KeyOf(key), new HybridCacheTenantListEntry(tenants), new HybridCacheEntryOptions { Expiration = expiration }, null, ct);
            return null;
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    /// <inheritdoc />
    public async ValueTask<Failure?> RemoveAsync(string key, CancellationToken ct)
    {
        try
        {
            await cache.RemoveAsync(TenantCacheFormat.KeyOf(key), ct);
            return null;
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    private static Failure ErrorOf(Exception exception, CancellationToken ct) =>
        exception is OperationCanceledException && ct.IsCancellationRequested
            ? new Failure(FailureTypes.OperationCancelled, "The HybridCache call was cancelled.", exception)
            : new Failure(FailureTypes.Unavailable, $"HybridCache failed with {exception.GetType().Name}.", exception);
}
