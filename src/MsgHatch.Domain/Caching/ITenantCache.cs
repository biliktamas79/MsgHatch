using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Caching;

/// <summary>
/// The invalidation of the cache of the stored tenants (D412). A consumer calls it after a change of the tenants outside
/// the library, for example a direct database update. A save or a delete through the tenant registry store needs no call.
/// </summary>
public interface ITenantCache
{
    /// <summary>Removes the cached list of the tenants, so the next read loads it from the store.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, or an error of the cache backend.</returns>
    ValueTask<Error?> InvalidateAsync(CancellationToken ct);
}
