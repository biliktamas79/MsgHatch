namespace MsgHatch;

/// <summary>
/// The route paths of the tenant API under its prefix (section 4.26, D394). <c>MsgHatch.AspNetCore</c> and the client
/// package compile this file, so a change of a route changes both sides in one commit.
/// </summary>
internal static class TenantApiRoutes
{
    public const string Tenants = "";
    public const string Tenant = "/{tenant}";

    /// <summary>The query values of the list of the tenants.</summary>
    public static class Query
    {
        public const string Limit = "limit";
        public const string After = "after";
    }
}
