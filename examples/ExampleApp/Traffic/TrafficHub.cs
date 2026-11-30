using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using MsgHatch.Channels.SignalR;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace ExampleApp.Traffic;

/// <summary>
/// The SignalR hub of the live traffic (D339). A caller joins one scope with <see cref="Watch"/>: a tenant, or one
/// company of a tenant. The publisher sends each window to the group of the scope. <see cref="TrafficAccess"/> checks
/// the roles and the claims of the caller.
/// </summary>
/// <param name="publisher">The stats publisher.</param>
[Authorize]
public sealed class TrafficHub(TrafficStatsPublisher publisher) : Hub
{
    private const string _groupItem = "traffic-group";

    /// <summary>
    /// Gives the tenants and the companies that the caller may watch: the scopes that the publisher saw, and the scope of
    /// the claims of the caller.
    /// </summary>
    /// <returns>The scopes of the caller.</returns>
    public IReadOnlyList<TrafficScope> GetScopes()
    {
        var caller = Context.User!;
        TrackScopeOfClaims(caller.FindFirst(TrafficAccess.TenantClaim)?.Value, caller.FindFirst(TrafficAccess.CompanyClaim)?.Value);
        return
        [
            .. publisher.KnownScopes()
                .Select(scope => new TrafficScope(
                    scope.Tenant,
                    TrafficAccess.CanWatch(caller, scope.Tenant, company: null),
                    [.. scope.Companies.Where(company => TrafficAccess.CanWatch(caller, scope.Tenant, company))],
                    TrafficAccess.CanSetInterval(caller, scope.Tenant)))
                .Where(static scope => scope.CanWatchTenant || scope.Companies.Count > 0)
                .OrderBy(static scope => scope.Tenant is null)
                .ThenBy(static scope => scope.Tenant, StringComparer.Ordinal),
        ];
    }

    /// <summary>Leaves the previous scope of the connection, and joins a tenant, or one company of it.</summary>
    /// <param name="tenant">The tenant, or null for the traffic with no tenant.</param>
    /// <param name="company">The company, or null for the whole tenant.</param>
    /// <returns>Null, or the name of the error type: <c>ValidationFailed</c> or <c>Forbidden</c>.</returns>
    public async Task<string?> Watch(string? tenant, string? company)
    {
        if (!IsValid(tenant, company))
        {
            return Errors.ValidationFailed.Name;
        }

        if (!TrafficAccess.CanWatch(Context.User!, tenant, company))
        {
            return TrafficNames.Forbidden;
        }

        var key = TenantKey.For(tenant is null ? null : new TenantId(tenant));
        var group = company is null ? SignalRGroups.ForTenant(key.Tenant) : SignalRGroups.ForCompany(key.Tenant, new CompanyId(company));
        if (Context.Items.TryGetValue(_groupItem, out var previous) && previous is string left)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, left);
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        Context.Items[_groupItem] = group;
        publisher.Track(key, company);
        return null;
    }

    private void TrackScopeOfClaims(string? tenant, string? company)
    {
        if (tenant is not null && IsValid(tenant, company))
        {
            publisher.Track(TenantKey.For(new TenantId(tenant)), company);
        }
    }

    private static bool IsValid(string? tenant, string? company) =>
        (tenant is null || !TenantId.Create(tenant).IsError) && (company is null || !CompanyId.Create(company).IsError);
}
