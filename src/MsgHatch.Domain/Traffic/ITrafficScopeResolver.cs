using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// Gives the company of the target of a try, so the second of a company has the tries of its users (D345). The default of
/// <c>UseTrafficMonitoring</c> gives the id of a company target only, and <c>UseSubscriptions</c> replaces it with a
/// resolver that also reads the company of a user.
/// </summary>
public interface ITrafficScopeResolver
{
    /// <summary>Gives the company of a target, or null. It never throws.</summary>
    /// <param name="tenant">The tenant of the target.</param>
    /// <param name="target">The target of a try.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The company, or null for a target with no company.</returns>
    ValueTask<string?> CompanyOfAsync(TenantKey tenant, DeliveryTarget target, CancellationToken ct);
}
