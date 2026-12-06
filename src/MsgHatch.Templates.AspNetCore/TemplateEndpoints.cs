using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.Management;

namespace MsgHatch.Templates.AspNetCore;

/// <summary>The HTTP endpoints of the template administration (section 4.22, D217, D224).</summary>
public static class TemplateEndpoints
{
    /// <summary>
    /// Maps the minimal API endpoints of <see cref="ITemplateQueries"/> and <see cref="ITemplateCommands"/>: the list of the
    /// templates, and the read, the save, and the delete of one part at <c>{prefix}/{messageType}/{language}/{part}/{kind}</c>
    /// (D231). Each route takes the optional query parameters <c>companyId</c> and <c>tenantId</c>, and uses the services of
    /// <see cref="TenantKey.For"/> that tenant, or of <see cref="TenantKey.None"/>, when
    /// <see cref="TemplateEndpointOptions.CanAccess"/> allows it (D369). Each route requires authorization, so the default
    /// policy of the host applies, and a host with no authorization serves no route (D474). The host adds its policy on the
    /// returned group, for example with <c>.RequireAuthorization("TemplateAdmin")</c>, and both policies apply. A host that
    /// wants anonymous routes calls <c>.AllowAnonymous()</c> on the returned group. A request body has at most 8 MiB, and a
    /// larger body gives 413 (D385). A <c>POST</c> or a <c>PUT</c> with no readable JSON content type gives 415, and so
    /// does a <c>DELETE</c> with a body that is not JSON (D487).
    /// </summary>
    /// <param name="routes">The endpoint route builder, for example the web application.</param>
    /// <param name="prefix">The path of the route group.</param>
    /// <param name="configure">The options of this group. With no <see cref="TemplateEndpointOptions.CanAccess"/>, a <c>tenantId</c> gives 403.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapMsgHatchTemplates(
        this IEndpointRouteBuilder routes, string prefix = "/templates", Action<TemplateEndpointOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(prefix);
        var options = new TemplateEndpointOptions();
        configure?.Invoke(options);
        var group = routes.MapGroup(prefix).WithMetadata(options, new BodySizeLimit()).RequireAuthorization()
            .AddEndpointFilter(JsonRequests.RequireJsonContentTypeAsync);
        TemplateRoutes.MapTo(group);
        return group;
    }

    /// <summary>
    /// 8 MiB holds the longest template text of 1,000,000 characters also when JSON escapes each character with 6 bytes
    /// (H-9, D385). The routing applies the limit before a route reads the body.
    /// </summary>
    private sealed class BodySizeLimit : IRequestSizeLimitMetadata
    {
        public long? MaxRequestBodySize => 8 * 1024 * 1024;
    }
}
