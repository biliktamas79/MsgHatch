using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;
using MsgHatch.Http;

namespace MsgHatch.Api.Client;

/// <summary>
/// The routes of the tenant API (section 4.26, D394). The generator writes <c>TenantApi</c>, which sends each call, escapes the
/// tenant id of the path, and gives each failure as a <see cref="Failure"/> (D233, D236). The tenants belong to the whole
/// system, so a route takes no <c>tenantId</c>.
/// </summary>
[HttpApi(typeof(TenantRequestJson), typeof(TenantResponseJson))]
internal interface ITenantApi
{
    [HttpCall("GET", TenantApiRoutes.Tenants)]
    Task<FailureOr<TenantPageResponse>> GetTenantsAsync(int limit, string? after, CancellationToken ct);

    [HttpCall("GET", TenantApiRoutes.Tenant)]
    Task<FailureOr<TenantEntryResponse>> GetTenantAsync(string tenant, CancellationToken ct);

    [HttpCall("PUT", TenantApiRoutes.Tenant)]
    Task<FailureOr<TenantEntryResponse>> SaveTenantAsync(string tenant, [HttpBody] TenantEntryRequest body, CancellationToken ct);

    [HttpCall("DELETE", TenantApiRoutes.Tenant)]
    Task<Failure?> DeleteTenantAsync(string tenant, CancellationToken ct);
}
