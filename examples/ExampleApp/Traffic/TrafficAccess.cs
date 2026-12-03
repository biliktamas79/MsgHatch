using System.Security.Claims;

namespace ExampleApp.Traffic;

/// <summary>
/// The access rules of the live traffic (D339), for <c>CanWatch</c> of the traffic hub of the library (D349), and for the
/// hub of the simulator. The operator role
/// <see cref="ExampleApplication.DeliveryAdmin"/> watches each scope. A tenant admin watches its tenant, or one company
/// of it. A company admin watches only its company. Only the operator sets the rate of the simulator, because the rate
/// applies to all tenants.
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
    /// <param name="ct">The token of the call. The rules read only the claims, so they complete at once.</param>
    /// <returns>True when the caller may watch the scope.</returns>
    public static ValueTask<bool> CanWatch(ClaimsPrincipal caller, string? tenant, string? company, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return ValueTask.FromResult(
            IsOperator(caller)
            || (IsAdminOf(caller, TenantAdmin, tenant))
            || (company is not null && IsAdminOf(caller, CompanyAdmin, tenant) && caller.FindFirstValue(CompanyClaim) == company));
    }

    /// <summary>Tells whether a caller may set the simulated events of each second.</summary>
    /// <param name="caller">The signed-in caller.</param>
    /// <returns>True for the operator.</returns>
    public static bool CanSetEventsPerSecond(ClaimsPrincipal caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return IsOperator(caller);
    }

    private static bool IsOperator(ClaimsPrincipal caller) => caller.IsInRole(ExampleApplication.DeliveryAdmin);

    private static bool IsAdminOf(ClaimsPrincipal caller, string role, string? tenant) =>
        tenant is not null && caller.IsInRole(role) && caller.FindFirstValue(TenantClaim) == tenant;
}
