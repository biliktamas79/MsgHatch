using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The default company of a try (D345): the id of a company target, and no company for a user target, a tenant target, or
/// an address target, because the core does not know the company of a user, and a router of the host can give an address
/// target another id (D352).
/// </summary>
internal sealed class CompanyTargetScopeResolver : ITrafficScopeResolver
{
    public ValueTask<IReadOnlyList<string?>> CompaniesOfAsync(TenantKey tenant, IReadOnlyList<DeliveryTarget> targets, CancellationToken ct) =>
        ValueTask.FromResult<IReadOnlyList<string?>>([.. targets.Select(static target => target.Kind == DeliveryTargetKind.Company ? target.Id : null)]);
}
