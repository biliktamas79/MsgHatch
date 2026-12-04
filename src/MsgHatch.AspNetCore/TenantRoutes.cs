using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using static MsgHatch.ErrorProblems;

namespace MsgHatch.AspNetCore;

/// <summary>
/// The routes of the tenant registry (section 4.26, D394). Each route calls <see cref="ITenantQueries"/> or
/// <see cref="ITenantCommands"/> of <see cref="TenantKey.None"/>, because the tenants belong to the whole system, and writes its
/// errors as problem details with the status of <see cref="ErrorProblems"/> and the member <c>errorType</c> (D233).
/// </summary>
internal static class TenantRoutes
{
    private static readonly TenantEndpointJson _json = TenantEndpointJson.Default;

    public static void MapTo(RouteGroupBuilder group)
    {
        group.MapGet(TenantApiRoutes.Tenants, (Delegate)GetTenantsAsync);
        group.MapGet(TenantApiRoutes.Tenant, GetTenantAsync);
        group.MapPut(TenantApiRoutes.Tenant, SaveTenantAsync);
        group.MapDelete(TenantApiRoutes.Tenant, DeleteTenantAsync);
    }

    private static async Task<IResult> GetTenantsAsync(HttpContext context)
    {
        var query = QueryOf(context.Request.Query);
        if (query.IsError)
        {
            return Problem(query.Error!);
        }

        var page = await Queries(context).GetTenantsAsync(query.Value, context.RequestAborted);
        return page.IsError ? Problem(page.Error!) : TypedResults.Json(TenantPageResponse.From(page.Value), _json.TenantPageResponse);
    }

    private static async Task<IResult> GetTenantAsync(HttpContext context, string tenant)
    {
        var id = TenantOf(context, tenant);
        if (id.IsError)
        {
            return Problem(id.Error!);
        }

        var entry = await Queries(context).GetTenantAsync(id.Value, context.RequestAborted);
        return entry.IsError ? Problem(entry.Error!) : TypedResults.Json(TenantEntryResponse.From(entry.Value), _json.TenantEntryResponse);
    }

    private static Task<IResult> SaveTenantAsync(HttpContext context, string tenant) =>
        DeliveryRoutes.WithBodyAsync(context, _json.TenantEntryRequest, async body =>
        {
            var id = TenantOf(context, tenant);
            if (id.IsError)
            {
                return Problem(id.Error!);
            }

            var saved = await Commands(context).SaveTenantAsync(
                new TenantEntry(id.Value, body.DisplayName, body.Description, body.Revision, default), context.RequestAborted);
            return saved.IsError ? Problem(saved.Error!) : TypedResults.Json(TenantEntryResponse.From(saved.Value), _json.TenantEntryResponse);
        });

    private static async Task<IResult> DeleteTenantAsync(HttpContext context, string tenant)
    {
        var id = TenantOf(context, tenant);
        return id.IsError ? Problem(id.Error!)
            : await Commands(context).DeleteTenantAsync(id.Value, context.RequestAborted) is { } error ? Problem(error)
            : TypedResults.NoContent();
    }

    /// <summary>
    /// The tenant of the path: the last segment of the raw target of the request, unescaped one time. The server keeps an
    /// escaped slash of a route value as <c>%2F</c>, but unescapes each other character, so the route value <c>a%2Fb</c> can
    /// be the id <c>a/b</c> or the id <c>a%2Fb</c> (checked fact of phase 66). A raw target that is not a path gives the route
    /// value.
    /// </summary>
    private static ErrorOr<TenantId> TenantOf(HttpContext context, string routeValue)
    {
        var raw = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
        if (raw is not { Length: > 0 } || raw[0] != '/')
        {
            return TenantId.Create(routeValue);
        }

        var path = raw.Split('?', 2)[0];
        return TenantId.Create(Uri.UnescapeDataString(path[(path.LastIndexOf('/') + 1)..]));
    }

    /// <summary>The query of the list: <c>limit</c> as a whole number, by default 100, and <c>after</c> as a tenant id, by default none.</summary>
    private static ErrorOr<TenantQuery> QueryOf(IQueryCollection query)
    {
        var limit = query[TenantApiRoutes.Query.Limit];
        var after = query[TenantApiRoutes.Query.After];
        if (limit.Count > 1 || after.Count > 1)
        {
            return new Error(Errors.ValidationFailed, "A request must have at most one limit and at most one after.");
        }

        var limitValue = new TenantQuery().Limit;
        if (limit.Count == 1 && !int.TryParse(limit[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out limitValue))
        {
            return new Error(Errors.ValidationFailed, "limit must be a whole number.");
        }

        if (after.Count == 0)
        {
            return new TenantQuery(limitValue);
        }

        var cursor = TenantId.Create(after[0]);
        return cursor.IsError ? cursor.Error! : new TenantQuery(limitValue, cursor.Value);
    }

    private static ITenantQueries Queries(HttpContext context) => context.RequestServices.GetRequiredKeyedService<ITenantQueries>(TenantKey.None);

    private static ITenantCommands Commands(HttpContext context) => context.RequestServices.GetRequiredKeyedService<ITenantCommands>(TenantKey.None);
}
