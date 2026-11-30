using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using MsgHatch.Channels.SignalR;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace ExampleApp.Traffic;

/// <summary>
/// The SignalR hub of the live traffic (D339). A caller joins one scope with <see cref="Watch"/>: a tenant, or one
/// company of a tenant. The publisher sends each closed second to the group of each watched scope.
/// <see cref="TrafficAccess"/> checks the roles and the claims of the caller. The operator also sets the rate of the
/// simulator (D340).
/// </summary>
/// <param name="publisher">The stats publisher.</param>
/// <param name="simulator">The traffic simulator.</param>
[Authorize]
public sealed class TrafficHub(TrafficStatsPublisher publisher, TrafficSimulator simulator) : Hub
{
    private const string _scopeItem = "traffic-scope";

    /// <summary>
    /// Gives the tenants and the companies that the caller may watch: the scopes that the publisher saw, and the scope of
    /// the claims of the caller.
    /// </summary>
    /// <returns>The scopes of the caller, the traffic with no tenant last.</returns>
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
                    [.. scope.Companies.Where(company => TrafficAccess.CanWatch(caller, scope.Tenant, company))]))
                .Where(static scope => scope.CanWatchTenant || scope.Companies.Count > 0)
                .OrderBy(static scope => scope.Tenant is null)
                .ThenBy(static scope => scope.Tenant, StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// Leaves the previous scope of the connection, joins a tenant or one company of it, and gives the kept seconds of
    /// the scope for the backfill of the chart.
    /// </summary>
    /// <param name="tenant">The tenant, or null for the traffic with no tenant.</param>
    /// <param name="company">The company, or null for the whole tenant.</param>
    /// <returns>The kept seconds, or the error type <c>ValidationFailed</c> or <c>Forbidden</c>.</returns>
    public async Task<TrafficWatch> Watch(string? tenant, string? company)
    {
        if (!IsValid(tenant, company))
        {
            return new TrafficWatch(Errors.ValidationFailed.Name, publisher.HistorySeconds, []);
        }

        if (!TrafficAccess.CanWatch(Context.User!, tenant, company))
        {
            return new TrafficWatch(TrafficNames.Forbidden, publisher.HistorySeconds, []);
        }

        await LeaveScopeAsync();
        var scope = new WatchedScope(TenantKey.For(tenant is null ? null : new TenantId(tenant)), company);
        await Groups.AddToGroupAsync(Context.ConnectionId, scope.Group);
        Context.Items[_scopeItem] = scope;
        return new TrafficWatch(ErrorType: null, publisher.HistorySeconds, publisher.Watch(scope.Tenant, scope.Company));
    }

    /// <summary>Gives the state of the simulator, and tells whether the caller may set its rate.</summary>
    /// <returns>The state of the simulator.</returns>
    public TrafficSimulatorState GetSimulator() =>
        new(simulator.Enabled, TrafficAccess.CanSetEventsPerSecond(Context.User!), simulator.EventsPerSecond);

    /// <summary>Sets the simulated events of each second for all tenants.</summary>
    /// <param name="eventsPerSecond">The rate, 0.1 to 100.</param>
    /// <returns>Null, or the error type <c>Forbidden</c> or <c>ValidationFailed</c>.</returns>
    public string? SetEventsPerSecond(double eventsPerSecond)
    {
        if (!TrafficAccess.CanSetEventsPerSecond(Context.User!))
        {
            return TrafficNames.Forbidden;
        }

        if (eventsPerSecond is not (>= TrafficSimulatorOptions.MinEventsPerSecond and <= TrafficSimulatorOptions.MaxEventsPerSecond))
        {
            return Errors.ValidationFailed.Name;
        }

        simulator.EventsPerSecond = eventsPerSecond;
        return null;
    }

    /// <inheritdoc/>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await LeaveScopeAsync();
        await base.OnDisconnectedAsync(exception);
    }

    private async Task LeaveScopeAsync()
    {
        if (Context.Items.TryGetValue(_scopeItem, out var item) && item is WatchedScope previous)
        {
            publisher.Unwatch(previous.Tenant, previous.Company);
            Context.Items.Remove(_scopeItem);
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, previous.Group);
        }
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

    private sealed record WatchedScope(TenantKey Tenant, string? Company)
    {
        public string Group => Company is null ? SignalRGroups.ForTenant(Tenant.Tenant) : SignalRGroups.ForCompany(Tenant.Tenant, new CompanyId(Company));
    }
}
