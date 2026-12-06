using System.Security.Claims;
using MsgHatch.Domain.Identity;

namespace MsgHatch.AspNetCore;

/// <summary>
/// The options of one mapping of <see cref="DeliveryEndpoints.MapMsgHatchDelivery"/>,
/// <see cref="DeliveryEndpoints.MapMsgHatchDeliveryContent"/>, or <see cref="DeliveryEndpoints.MapMsgHatchDeliveryGlobal"/>
/// (section 4.19, D369, D475). Each mapping has its own options.
/// </summary>
public sealed class DeliveryEndpointOptions
{
    /// <summary>
    /// Tells whether a caller may use the data of a tenant: the caller, the tenant of the query value <c>tenantId</c> or null
    /// for a request with no <c>tenantId</c>, and the token of the request. With no function, a request with <c>tenantId</c>
    /// gives 403 <c>Rejected</c>, and a request with no <c>tenantId</c> runs. With a function, each request asks it, and a
    /// refusal gives 403 <c>Rejected</c>. The pause, resume, purge, and test data routes of
    /// <see cref="DeliveryEndpoints.MapMsgHatchDeliveryGlobal"/> act on all tenants, so they take no <c>tenantId</c>, and
    /// ask the function with no tenant (D475).
    /// </summary>
    public Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>? CanAccess { get; set; }
}
