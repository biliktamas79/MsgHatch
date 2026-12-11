namespace MsgHatch.AdminUI.Blazor;

/// <summary>
/// The authorization policy of each page of the admin UI packages (D358). Each page has
/// <c>[Authorize(Policy = AdminUIPolicy.Name)]</c>, so the check runs on the first request of a page and, with
/// <c>AuthorizeRouteView</c> in the router of the host, also on each navigation in the circuit. The host registers the
/// policy, for example with <c>options.AddPolicy(AdminUIPolicy.Name, p => p.RequireRole("MsgHatchAdmin"))</c>.
/// </summary>
public static class AdminUIPolicy
{
    /// <summary>The name of the policy.</summary>
    public const string Name = "MsgHatchAdmin";
}
