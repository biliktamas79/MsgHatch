using System.Runtime.CompilerServices;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.AspNetCore;

/// <summary>
/// The SignalR hub of the live traffic (D346). It streams each watch, so the kept seconds and the live seconds come in one
/// ordered sequence. The <see cref="TrafficHubOptions"/> of the services decide what a caller may watch, also with Azure
/// SignalR Service, which gives the hub no endpoint (D385). A connection has at most <see cref="MaxWatchesOfAConnection"/>
/// watches at a time. An error is a <see cref="HubException"/> with the name of its error type as its message.
/// </summary>
/// <param name="queries">The traffic queries of <c>TenantKey.None</c>, which watch each tenant (D344).</param>
/// <param name="options">The rules of the host.</param>
internal sealed class TrafficHub(ITrafficQueries queries, IOptions<TrafficHubOptions> options) : Hub
{
    /// <summary>The watches that one connection can have at a time. The next watch gives <c>Rejected</c> (D385).</summary>
    public const int MaxWatchesOfAConnection = 10;

    private static readonly ClaimsPrincipal _anonymous = new();
    private static readonly object _watchesKey = new();

    /// <summary>Gives the connection its count of watches, before the connection can call a method.</summary>
    /// <returns>The completed task.</returns>
    public override Task OnConnectedAsync()
    {
        Context.Items[_watchesKey] = new WatchCount();
        return Task.CompletedTask;
    }

    /// <summary>Gives the tenants and the companies that the caller may watch, as body records (D550).</summary>
    /// <returns>The scopes of the caller, the traffic with no tenant last.</returns>
    public async Task<IReadOnlyList<TrafficScopeResponse>> GetScopes()
    {
        var scopes = await queries.GetScopesAsync(Context.ConnectionAborted);
        if (scopes.IsFailure)
        {
            throw ErrorOf(scopes.Failure);
        }

        if (options.Value.CanWatch is not { } canWatch)
        {
            return [];
        }

        var caller = Context.User ?? _anonymous;
        var ct = Context.ConnectionAborted;
        List<TrafficScopeResponse> allowed = [];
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
                allowed.Add(new TrafficScopeResponse { Tenant = scope.Tenant, CanWatchTenant = canWatchTenant, Companies = companies });
            }
        }

        return allowed;
    }

    /// <summary>
    /// Streams the kept seconds of a scope, and then each closed second, as body records (D550), until the caller ends the
    /// stream. A transient error of the queries does not end the stream.
    /// </summary>
    /// <param name="tenant">The tenant, or null for the traffic with no tenant.</param>
    /// <param name="company">The company, or null for the whole tenant.</param>
    /// <param name="ct">The token of the stream.</param>
    /// <returns>The seconds of the scope.</returns>
    public async IAsyncEnumerable<TrafficSecondResponse> Watch(string? tenant, string? company, [EnumeratorCancellation] CancellationToken ct)
    {
        if (TrafficRules.CheckScope(tenant, company) is { } invalid)
        {
            throw ErrorOf(invalid);
        }

        if (options.Value.CanWatch is not { } canWatch || !await canWatch(Context.User ?? _anonymous, tenant, company, ct))
        {
            throw ErrorOf(new Failure(FailureTypes.Rejected));
        }

        var watches = (WatchCount)Context.Items[_watchesKey]!;
        if (Interlocked.Increment(ref watches.Value) > MaxWatchesOfAConnection)
        {
            Interlocked.Decrement(ref watches.Value);
            throw ErrorOf(new Failure(FailureTypes.Rejected));
        }

        try
        {
            await foreach (var item in queries.WatchAsync(tenant, company, ct))
            {
                if (!item.IsFailure)
                {
                    yield return TrafficSecondResponse.From(item.Value);
                }
                else if (!item.Failure.Type.IsTransient)
                {
                    throw ErrorOf(item.Failure);
                }
            }
        }
        finally
        {
            Interlocked.Decrement(ref watches.Value);
        }
    }

    private static HubException ErrorOf(Failure error) => new(error.Type.Name);

    /// <summary>The watches of one connection.</summary>
    private sealed class WatchCount
    {
        public int Value;
    }
}
