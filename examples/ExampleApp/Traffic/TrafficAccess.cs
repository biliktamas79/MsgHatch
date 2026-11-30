using System.Security.Claims;

namespace ExampleApp.Traffic;

/// <summary>
/// The access rules of the live traffic (D339), for the traffic hub and the interval API. The operator role
/// <see cref="ExampleApplication.DeliveryAdmin"/> watches each scope. A tenant admin watches its tenant, or one company
/// of it. A company admin watches only its company, and cannot set the interval.
/// </summary>
public static class TrafficAccess
{
    /// <summary>The role of a tenant admin, with the claim <see cref="TenantClaim"/>.</summary>
    public const string TenantAdmin = "TenantAdmin";

    /// <summary>The role of a company admin, with the claims <see cref="TenantClaim"/> and <see cref="CompanyClaim"/>.</summary>
    public const string CompanyAdmin = "CompanyAdmin";

    /// <summary>The claim of the tenant of an admin, as <c>dotnet user-jwts create --claim tenant=north</c> writes it.</summary>
    public const string TenantClaim = "tenant";

    /// <summary>The claim of the company of a company admin.</summary>
    public const string CompanyClaim = "company";

    /// <summary>Tells whether a caller may watch a tenant, or one company of it.</summary>
    /// <param name="caller">The signed-in caller.</param>
    /// <param name="tenant">The tenant, or null for the traffic with no tenant.</param>
    /// <param name="company">The company, or null for the whole tenant.</param>
    /// <returns>True when the caller may watch the scope.</returns>
    public static bool CanWatch(ClaimsPrincipal caller, string? tenant, string? company)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return IsOperator(caller)
            || (IsAdminOf(caller, TenantAdmin, tenant))
            || (company is not null && IsAdminOf(caller, CompanyAdmin, tenant) && caller.FindFirstValue(CompanyClaim) == company);
    }

    /// <summary>Tells whether a caller may set the interval of a tenant.</summary>
    /// <param name="caller">The signed-in caller.</param>
    /// <param name="tenant">The tenant, or null for the traffic with no tenant.</param>
    /// <returns>True for the operator and for the tenant admin of the tenant.</returns>
    public static bool CanSetInterval(ClaimsPrincipal caller, string? tenant)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return IsOperator(caller) || IsAdminOf(caller, TenantAdmin, tenant);
    }

    /// <summary>Tells whether a caller may read the interval of a tenant.</summary>
    /// <param name="caller">The signed-in caller.</param>
    /// <param name="tenant">The tenant, or null for the traffic with no tenant.</param>
    /// <returns>True for each caller who may watch a scope of the tenant.</returns>
    public static bool CanReadInterval(ClaimsPrincipal caller, string? tenant) =>
        CanSetInterval(caller, tenant) || IsAdminOf(caller, CompanyAdmin, tenant);

    private static bool IsOperator(ClaimsPrincipal caller) => caller.IsInRole(ExampleApplication.DeliveryAdmin);

    private static bool IsAdminOf(ClaimsPrincipal caller, string role, string? tenant) =>
        tenant is not null && caller.IsInRole(role) && caller.FindFirstValue(TenantClaim) == tenant;
}
