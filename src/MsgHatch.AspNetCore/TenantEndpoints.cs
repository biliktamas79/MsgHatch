using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using MsgHatch.Domain.Management;

namespace MsgHatch.AspNetCore;

/// <summary>
/// The HTTP endpoints of the tenant registry (section 4.26, D394). The group requires authorization, so the default policy
/// of the host applies (D474). The host adds its policy on the returned group, for example with
/// <c>.RequireAuthorization("TenantRegistryAdmin")</c>.
/// </summary>
public static class TenantEndpoints
{
    /// <summary>
    /// Maps the tenant routes. <c>GET {prefix}</c> with the query values <c>limit</c> and <c>after</c> gives a page of the
    /// tenants, and <c>GET</c>, <c>PUT</c>, and <c>DELETE {prefix}/{tenant}</c> read, save, and delete one tenant, through
    /// <see cref="ITenantQueries"/> and <see cref="ITenantCommands"/> of <c>TenantKey.None</c>. The routes act on the list of
    /// all tenants, so they take no <c>tenantId</c> and ask no <c>CanAccess</c> (D369): the policy of the group decides. The
    /// client escapes the tenant id in the path with <see cref="Uri.EscapeDataString(string)"/>. Each route requires
    /// authorization, so the default policy of the host applies, and a host with no authorization serves no route (D474). The
    /// host adds its policy on the returned group, and both policies apply. A host that wants anonymous routes calls
    /// <c>.AllowAnonymous()</c> on the returned group. A <c>POST</c> or a <c>PUT</c> with no readable JSON content type
    /// gives 415, and so does a <c>DELETE</c> with a body that is not JSON (D487). A request body has at most 64 KiB, and a
    /// larger body gives 413 (D478).
    /// </summary>
    /// <param name="routes">The endpoint route builder, for example the web application.</param>
    /// <param name="prefix">The path of the route group.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapMsgHatchTenants(this IEndpointRouteBuilder routes, string prefix = "/tenants")
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(prefix);
        var group = routes.MapGroup(prefix).WithMetadata(new BodySizeLimit(BodySizeLimit.Management)).RequireAuthorization()
            .AddEndpointFilter(JsonRequests.RequireJsonContentTypeAsync);
        TenantRoutes.MapTo(group);
        return group;
    }
}
