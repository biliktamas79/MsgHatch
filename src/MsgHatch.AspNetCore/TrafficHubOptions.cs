using System.Security.Claims;

namespace MsgHatch.AspNetCore;

/// <summary>
/// The rules of the traffic hub (D346). The host sets them in its services, for example with
/// <c>services.Configure&lt;TrafficHubOptions&gt;(...)</c>, so the hub also reads them with Azure SignalR Service (D385).
/// </summary>
public sealed class TrafficHubOptions
{
    /// <summary>
    /// Tells whether a caller may watch a tenant, or one company of it: the caller, the tenant or null for the traffic with
    /// no tenant, the company or null for the whole tenant, and the token of the call. The hub awaits it, so a rule can
    /// read a database (D378). With no function, each watch fails with <c>Rejected</c>, and the hub gives no scope, so a
    /// host must state its rules.
    /// </summary>
    public Func<ClaimsPrincipal, string?, string?, CancellationToken, ValueTask<bool>>? CanWatch { get; set; }
}
