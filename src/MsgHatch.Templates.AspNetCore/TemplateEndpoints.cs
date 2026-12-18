using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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
    /// larger body gives 413 (D385, D478). A <c>POST</c> or a <c>PUT</c> with no readable JSON content type gives 415, and so
    /// does a <c>DELETE</c> with a body that is not JSON (D487). The routes of the static files at
    /// <c>{prefix}/files/{language}/{name}</c> read, save, and delete the bytes of one file as <c>application/octet-stream</c>
    /// (D617): a body has at most <see cref="TemplateFileOptions.MaxFileBytes"/>, and a <c>PUT</c> with another content type
    /// gives 415.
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
        var maxFileBytes = routes.ServiceProvider.GetRequiredService<IOptions<TemplateFileOptions>>().Value.MaxFileBytes;
        var group = routes.MapGroup(prefix).WithMetadata(options).RequireAuthorization();
        TemplateRoutes.MapTo(
            group.MapGroup(string.Empty).WithMetadata(new BodySizeLimit(BodySizeLimit.Templates)).AddEndpointFilter(JsonRequests.RequireJsonContentTypeAsync));
        TemplateRoutes.MapFilesTo(
            group.MapGroup(string.Empty).WithMetadata(new BodySizeLimit(maxFileBytes)).AddEndpointFilter(TemplateRoutes.RequireOctetStreamContentTypeAsync));
        return group;
    }
}
