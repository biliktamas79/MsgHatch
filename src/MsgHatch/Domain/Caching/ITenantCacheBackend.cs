using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Domain.Caching;

/// <summary>
/// The cache of the stored tenants (D412): one entry with the list of each tenant of the tenant registry store, in the
/// ordinal order of the ids. The default backend keeps the list in the process. The packages
/// <c>MsgHatch.Caching.Hybrid</c> and <c>MsgHatch.Caching.FusionCache</c> implement it on HybridCache and FusionCache, so a
/// host can add a distributed level, and with FusionCache a backplane (D413). It is a thread-safe singleton. Each method
/// returns an error for a failure and does not throw.
/// </summary>
public interface ITenantCacheBackend
{
    /// <summary>Gives the tenants of a key, or null for a miss. A miss stores nothing.</summary>
    /// <param name="key">The key.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The tenants, null, or an error.</returns>
    ValueTask<FailureOr<IReadOnlyList<TenantEntry>?>> TryGetTenantListAsync(string key, CancellationToken ct);

    /// <summary>Keeps the tenants of a key, also an empty list, with an expiration.</summary>
    /// <param name="key">The key.</param>
    /// <param name="tenants">The tenants in the ordinal order of the ids. The caller does not change the list after the call.</param>
    /// <param name="expiration">The time that the cache keeps the entry.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, or an error.</returns>
    ValueTask<Failure?> SetTenantListAsync(string key, IReadOnlyList<TenantEntry> tenants, TimeSpan expiration, CancellationToken ct);

    /// <summary>Removes the entry of a key. A key with no entry gives no error.</summary>
    /// <param name="key">The key.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, or an error.</returns>
    ValueTask<Failure?> RemoveAsync(string key, CancellationToken ct);
}
