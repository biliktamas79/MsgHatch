using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The queries of the tenant registry for a management client, for example an admin page (D394). The tenants belong to the
/// whole system, so each tenant key gives the same values. A caller must not await one returned
/// <see cref="ValueTask{TResult}"/> two times.
/// </summary>
public interface ITenantQueries
{
    /// <summary>Gives one page of the tenants, in the ordinal order of the ids (D377).</summary>
    /// <param name="query">The limit of the page, 1 to 500, and the cursor.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The page, <see cref="FailureTypes.ValidationFailed"/> for a query that breaks <see cref="TenantEntryRules"/>,
    /// <see cref="FailureTypes.NotFound"/> for a host with no tenant registry store, or the error of the store.
    /// </returns>
    ValueTask<FailureOr<TenantPage>> GetTenantsAsync(TenantQuery query, CancellationToken ct);

    /// <summary>Gives one tenant.</summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The entry, <see cref="FailureTypes.NotFound"/> for an unknown tenant or for a host with no tenant registry store,
    /// <see cref="FailureTypes.ValidationFailed"/> for <c>default(TenantId)</c>, or the error of the store.
    /// </returns>
    ValueTask<FailureOr<TenantEntry>> GetTenantAsync(TenantId tenant, CancellationToken ct);
}
