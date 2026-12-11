using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// Lists the tenants that have their own storage, for a setup with one storage for each tenant (D125). The consumer
/// implements it. The dispatch composites call <see cref="GetTenantsAsync"/> one time for each claim, count, delete, and
/// purge. The management routes of the <c>.AspNetCore</c> packages call <see cref="ContainsAsync"/> one time for each request
/// with the query value <c>tenantId</c>, and refuse a tenant that the source does not have before a keyed resolve (D370).
/// A caller must not await one <see cref="ValueTask"/> two times.
/// </summary>
public interface ITenantSource
{
    /// <summary>
    /// Gives each tenant that has its own storage. The order is the order of the turns of the dispatch composites, so a
    /// stable order keeps the turns fair.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The tenants.</returns>
    ValueTask<FailureOr<IReadOnlyList<TenantId>>> GetTenantsAsync(CancellationToken ct);

    /// <summary>
    /// Tells whether the source has a tenant, with the ordinal case of <see cref="TenantId"/>. The default reads the whole
    /// list of <see cref="GetTenantsAsync"/> for each call, so a source with many tenants, or a source that reads a store,
    /// overrides it with a lookup of one tenant.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>True when the source has the tenant.</returns>
    async ValueTask<FailureOr<bool>> ContainsAsync(TenantId tenant, CancellationToken ct)
    {
        var tenants = await GetTenantsAsync(ct);
        return tenants.IsFailure ? tenants.Failure! : tenants.Value.Contains(tenant);
    }
}
