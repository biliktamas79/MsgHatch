using MsgHatch.Domain.Identity;

namespace MsgHatch.AdminUI.Blazor;

/// <summary>The addresses of the tenant pages of the core admin UI, so that a host can link to a page (D394).</summary>
public static class TenantAdminRoutes
{
    /// <summary>The address of the tenant list.</summary>
    public const string Tenants = "/msghatch/tenants";

    /// <summary>The address of the page of a new tenant.</summary>
    public const string NewTenant = Tenants + "/new";

    internal const string TenantEditTemplate = Tenants + "/{TenantName}/edit";

    /// <summary>Gives the address of the edit page of one tenant. The tenant id is escaped as one segment of the path.</summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>For example <c>/msghatch/tenants/north/edit</c>.</returns>
    public static string TenantEdit(TenantId tenant) => $"{Tenants}/{Uri.EscapeDataString(tenant.Value)}/edit";
}
