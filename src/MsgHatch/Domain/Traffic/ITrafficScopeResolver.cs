using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// Gives the companies of the targets of the tries of a tenant, so the second of a company has the tries of its users
/// (D345). The traffic monitor calls it one time for each tenant of a closed second (D555). The default of
/// <c>UseTrafficMonitoring</c> gives the id of a company target only, and <c>UseSubscriptions</c> replaces it with a
/// resolver that also reads the companies of the users.
/// </summary>
public interface ITrafficScopeResolver
{
    /// <summary>Gives one company or null for each target, in the order of the targets. It never throws.</summary>
    /// <param name="tenant">The tenant of the targets.</param>
    /// <param name="targets">The targets of the tries.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The company of each target, or null for a target with no company.</returns>
    ValueTask<IReadOnlyList<string?>> CompaniesOfAsync(TenantKey tenant, IReadOnlyList<DeliveryTarget> targets, CancellationToken ct);
}
