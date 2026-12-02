using System.Security.Claims;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Templates.AspNetCore;

/// <summary>The options of one mapping of <see cref="TemplateEndpoints.MapMsgHatchTemplates"/> (section 4.22, D369).</summary>
public sealed class TemplateEndpointOptions
{
    /// <summary>
    /// Tells whether a caller may use the data of a tenant: the caller, the tenant of the query value <c>tenantId</c> or null
    /// for a request with no <c>tenantId</c>, and the token of the request. With no function, a request with <c>tenantId</c>
    /// gives 403 <c>Rejected</c>, and a request with no <c>tenantId</c> runs. With a function, each request asks it, and a
    /// refusal gives 403 <c>Rejected</c>.
    /// </summary>
    public Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>? CanAccess { get; set; }
}
