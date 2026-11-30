using System.Security.Claims;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace ExampleApp.Traffic;

/// <summary>
/// The interval API of the live traffic (D339): <c>GET</c> and <c>PUT /api/traffic/interval?tenant={tenant}</c>. No
/// <c>tenant</c> means the traffic with no tenant. An error is a problem with the member <c>errorType</c>, as in the
/// other APIs of the example (D233).
/// </summary>
public static class TrafficEndpoints
{
    /// <summary>Maps the interval API for signed-in callers. <see cref="TrafficAccess"/> checks the rights of each call.</summary>
    /// <param name="app">The routes of the app.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapTrafficInterval(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(TrafficNames.IntervalRoute).RequireAuthorization();
        group.MapGet(string.Empty, GetInterval);
        group.MapPut(string.Empty, SetInterval);
        return group;
    }

    private static IResult GetInterval(string? tenant, ClaimsPrincipal caller, TrafficStatsPublisher publisher)
    {
        if (TenantKeyOf(tenant) is not { } key)
        {
            return Problem(Errors.ValidationFailed);
        }

        return TrafficAccess.CanReadInterval(caller, tenant)
            ? Results.Ok(new TrafficInterval(publisher.IntervalOf(key)))
            : Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    private static IResult SetInterval(string? tenant, TrafficInterval body, ClaimsPrincipal caller, TrafficStatsPublisher publisher)
    {
        if (TenantKeyOf(tenant) is not { } key)
        {
            return Problem(Errors.ValidationFailed);
        }

        if (!TrafficAccess.CanSetInterval(caller, tenant))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        if (body.Seconds is < TrafficNames.MinIntervalSeconds or > TrafficNames.MaxIntervalSeconds)
        {
            return Problem(Errors.ValidationFailed);
        }

        publisher.SetInterval(key, body.Seconds);
        return Results.NoContent();
    }

    private static TenantKey? TenantKeyOf(string? tenant)
    {
        if (tenant is null)
        {
            return TenantKey.None;
        }

        var id = TenantId.Create(tenant);
        return id.IsError ? null : TenantKey.For(id.Value);
    }

    private static IResult Problem(ErrorType error) =>
        Results.Problem(statusCode: error.Code, extensions: new Dictionary<string, object?> { ["errorType"] = error.Name });
}
