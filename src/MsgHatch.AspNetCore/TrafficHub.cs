using System.Runtime.CompilerServices;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.AspNetCore;

/// <summary>
/// The SignalR hub of the live traffic (D346). It streams each watch, so it keeps no state of a watcher, and the kept
/// seconds and the live seconds come in one ordered sequence. The <see cref="TrafficHubOptions"/> of its mapping decide
/// what a caller may watch. An error is a <see cref="HubException"/> with the name of its error type as its message.
/// </summary>
/// <param name="queries">The traffic queries of <c>TenantKey.None</c>, which watch each tenant (D344).</param>
internal sealed class TrafficHub(ITrafficQueries queries) : Hub
{
    private static readonly ClaimsPrincipal _anonymous = new();

    /// <summary>Gives the tenants and the companies that the caller may watch.</summary>
    /// <returns>The scopes of the caller, the traffic with no tenant last.</returns>
    public async Task<IReadOnlyList<TrafficScope>> GetScopes()
    {
        var scopes = await queries.GetScopesAsync(Context.ConnectionAborted);
        if (scopes.IsError)
        {
            throw ErrorOf(scopes.Error);
        }

        if (CanWatchOfMapping() is not { } canWatch)
        {
            return [];
        }

        var caller = Context.User ?? _anonymous;
        var ct = Context.ConnectionAborted;
        List<TrafficScope> allowed = [];
        foreach (var scope in scopes.Value)
        {
            var canWatchTenant = scope.CanWatchTenant && await canWatch(caller, scope.Tenant, null, ct);
            List<string> companies = [];
            foreach (var company in scope.Companies)
            {
                if (await canWatch(caller, scope.Tenant, company, ct))
                {
                    companies.Add(company);
                }
            }

            if (canWatchTenant || companies.Count > 0)
            {
                allowed.Add(new TrafficScope(scope.Tenant, canWatchTenant, companies));
            }
        }

        return allowed;
    }

    /// <summary>
    /// Streams the kept seconds of a scope, and then each closed second, until the caller ends the stream. A transient
    /// error of the queries does not end the stream.
    /// </summary>
    /// <param name="tenant">The tenant, or null for the traffic with no tenant.</param>
    /// <param name="company">The company, or null for the whole tenant.</param>
    /// <param name="ct">The token of the stream.</param>
    /// <returns>The seconds of the scope.</returns>
    public async IAsyncEnumerable<TrafficSecond> Watch(string? tenant, string? company, [EnumeratorCancellation] CancellationToken ct)
    {
        if (TrafficRules.CheckScope(tenant, company) is { } invalid)
        {
            throw ErrorOf(invalid);
        }

        if (CanWatchOfMapping() is not { } canWatch || !await canWatch(Context.User ?? _anonymous, tenant, company, ct))
        {
            throw ErrorOf(new Error(Errors.Rejected));
        }

        await foreach (var item in queries.WatchAsync(tenant, company, ct))
        {
            if (!item.IsError)
            {
                yield return item.Value;
            }
            else if (!item.Error.Type.IsTransient)
            {
                throw ErrorOf(item.Error);
            }
        }
    }

    private Func<ClaimsPrincipal, string?, string?, CancellationToken, ValueTask<bool>>? CanWatchOfMapping() =>
        Context.GetHttpContext()?.GetEndpoint()?.Metadata.GetMetadata<TrafficHubOptions>()?.CanWatch;

    private static HubException ErrorOf(Error error) => new(error.Type.Name);
}
