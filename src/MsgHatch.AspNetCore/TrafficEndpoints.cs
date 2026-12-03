using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.AspNetCore;

/// <summary>
/// The SignalR hub of the live traffic (D346). The host calls <c>AddSignalR</c>, and adds its own authorization on the
/// returned builder, for example with <c>.RequireAuthorization("TrafficAdmin")</c>.
/// </summary>
public static class TrafficEndpoints
{
    /// <summary>
    /// Maps the traffic hub with the rules of <see cref="TrafficHubOptions"/> in the services. Its method <c>GetScopes</c>
    /// gives the scopes of <see cref="ITrafficQueries"/> that the caller may watch, and its streaming method
    /// <c>Watch(tenant, company)</c> gives the seconds of <see cref="ITrafficQueries.WatchAsync"/>. A scope with an id that is
    /// not valid gives <c>ValidationFailed</c>, and a scope that <see cref="TrafficHubOptions.CanWatch"/> does not allow, or
    /// a watch after 10 watches of the connection, gives <c>Rejected</c> (D385).
    /// </summary>
    /// <param name="routes">The endpoint route builder, for example the web application.</param>
    /// <param name="pattern">The path of the hub.</param>
    /// <returns>The builder of the hub endpoint.</returns>
    public static HubEndpointConventionBuilder MapMsgHatchTraffic(this IEndpointRouteBuilder routes, string pattern = TrafficHubNames.DefaultPath)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        return routes.MapHub<TrafficHub>(pattern);
    }
}
