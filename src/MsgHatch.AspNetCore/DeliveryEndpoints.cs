using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;

namespace MsgHatch.AspNetCore;

/// <summary>
/// The HTTP endpoints of the delivery management API (section 4.19, D54, D109). The overview and the actions of one tenant
/// are one route group, the content is a second route group, and the actions on all tenants are a third route group
/// (D475), so that the host can give the content a stricter authorization policy, and the actions on all tenants their
/// own access rule. Each group requires authorization, so the default policy of the host applies (D474). The host adds its
/// policy on each returned group, for example with <c>.RequireAuthorization("DeliveryAdmin")</c> and
/// <c>.RequireAuthorization("DeliveryContent")</c>, and both policies apply. A host that wants anonymous routes calls
/// <c>.AllowAnonymous()</c> on the returned group. The three groups have one prefix. Each group checks the content type in
/// one filter: a <c>POST</c> or a <c>PUT</c> with no readable JSON content type gives 415, and so does a <c>DELETE</c>
/// with a body that is not JSON (D487). A request body of each group has at most 64 KiB, and a larger body gives 413 (D478).
/// </summary>
public static class DeliveryEndpoints
{
    /// <summary>
    /// Maps the overview of <see cref="IDeliveryQueries"/> and the actions of <see cref="IDeliveryCommands"/> on one tenant
    /// (D289): the channels, the traffic, the pages of the inbox and the outbox, the detail of an outgoing message, and the
    /// retry and the cancel of the messages of a query. Each route takes the optional query parameter <c>tenantId</c>, and
    /// uses the queries or the commands of <see cref="TenantKey.For"/> that tenant, or of <see cref="TenantKey.None"/>, when
    /// <see cref="DeliveryEndpointOptions.CanAccess"/> allows it (D369). <see cref="MapMsgHatchDeliveryGlobal"/> maps the
    /// routes that act on all tenants (D475). An error gives the problem details of D233, with the member <c>errorType</c>.
    /// Each route requires authorization, so the default policy of the host applies, and a host with no authorization
    /// serves no route (D474). The host adds its policy on the returned group, and both policies apply. A host that wants
    /// anonymous routes calls <c>.AllowAnonymous()</c> on the returned group.
    /// </summary>
    /// <param name="routes">The endpoint route builder, for example the web application.</param>
    /// <param name="prefix">The path of the route group.</param>
    /// <param name="configure">The options of this group. With no <see cref="DeliveryEndpointOptions.CanAccess"/>, a <c>tenantId</c> gives 403.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapMsgHatchDelivery(
        this IEndpointRouteBuilder routes, string prefix = "/delivery", Action<DeliveryEndpointOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(prefix);
        var group = GroupWithOptions(routes, prefix, configure);
        DeliveryRoutes.MapOverviewTo(group);
        return group;
    }

    /// <summary>
    /// Maps the content routes of <see cref="IDeliveryQueries"/>: <c>GET {prefix}/inbox/{id}/content</c> gives the
    /// received message with its event, and <c>GET {prefix}/outbox/{id}/content</c> the outgoing message with its
    /// envelope, written with <c>MsgHatchJson</c> (D109). <c>GET {prefix}/outbox/{id}/attachments/{position}</c> gives one
    /// attachment file of an outgoing message with its content type and its file name (D617). Each route takes the optional query parameter <c>tenantId</c>, which
    /// <see cref="DeliveryEndpointOptions.CanAccess"/> of this group must allow (D369). Each route requires authorization,
    /// so the default policy of the host applies, and a host with no authorization serves no route (D474). The host adds its
    /// policy on the returned group, and both policies apply. A host that wants anonymous routes calls
    /// <c>.AllowAnonymous()</c> on the returned group.
    /// </summary>
    /// <param name="routes">The endpoint route builder, for example the web application.</param>
    /// <param name="prefix">The path of the route group.</param>
    /// <param name="configure">The options of this group. With no <see cref="DeliveryEndpointOptions.CanAccess"/>, a <c>tenantId</c> gives 403.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapMsgHatchDeliveryContent(
        this IEndpointRouteBuilder routes, string prefix = "/delivery", Action<DeliveryEndpointOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(prefix);
        var group = GroupWithOptions(routes, prefix, configure);
        DeliveryRoutes.MapContentTo(group);
        return group;
    }

    /// <summary>
    /// Maps the 4 routes of <see cref="IDeliveryCommands"/> of <see cref="TenantKey.None"/> that act on all tenants (D475):
    /// the pause and the resume of a channel, the purge, and the delete of the test data with <c>DELETE {prefix}/test-data</c>
    /// (D291). A host that does not call this method has no such route. A <c>tenantId</c> gives 400. Then each route asks
    /// <see cref="DeliveryEndpointOptions.CanAccess"/> of this group with no tenant, and a refusal gives 403
    /// <c>Rejected</c>. With no function, the routes run. An error gives the problem details of D233, with the member
    /// <c>errorType</c>. Each route requires authorization, so the default policy of the host applies, and a host with no
    /// authorization serves no route (D474). The host adds its policy on the returned group, and both policies apply. A host
    /// that wants anonymous routes calls <c>.AllowAnonymous()</c> on the returned group.
    /// </summary>
    /// <param name="routes">The endpoint route builder, for example the web application.</param>
    /// <param name="prefix">The path of the route group.</param>
    /// <param name="configure">The options of this group. With no <see cref="DeliveryEndpointOptions.CanAccess"/>, the routes run.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapMsgHatchDeliveryGlobal(
        this IEndpointRouteBuilder routes, string prefix = "/delivery", Action<DeliveryEndpointOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(prefix);
        var group = GroupWithOptions(routes, prefix, configure);
        DeliveryRoutes.MapGlobalTo(group);
        return group;
    }

    private static RouteGroupBuilder GroupWithOptions(IEndpointRouteBuilder routes, string prefix, Action<DeliveryEndpointOptions>? configure)
    {
        var options = new DeliveryEndpointOptions();
        configure?.Invoke(options);
        return routes.MapGroup(prefix).WithMetadata(options, new BodySizeLimit(BodySizeLimit.Management)).RequireAuthorization()
            .AddEndpointFilter(JsonRequests.RequireJsonContentTypeAsync);
    }
}
