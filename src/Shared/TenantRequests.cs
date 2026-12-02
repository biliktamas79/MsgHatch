using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch;

/// <summary>
/// The tenant of a request of a management route (D369): the query value <c>tenantId</c>, which the access rule of the host
/// must allow before a keyed resolve. The <c>.AspNetCore</c> packages of the management APIs compile this file.
/// </summary>
internal static class TenantRequests
{
    public const string QueryName = "tenantId";

    private static readonly Error _noRule = new(Errors.Rejected, "The host has no access rule, so the routes take no tenantId.");
    private static readonly Error _refused = new(Errors.Rejected, "The access rule of the host does not allow this tenant.");

    /// <summary>
    /// Gives the tenant key of a request. A <c>tenantId</c> that is not valid gives <see cref="Errors.ValidationFailed"/>
    /// before the rule. With no rule, a <c>tenantId</c> gives <see cref="Errors.Rejected"/>. With a rule, each request asks
    /// it, also a request with no tenant, and a refusal gives <see cref="Errors.Rejected"/>.
    /// </summary>
    public static async ValueTask<ErrorOr<TenantKey>> KeyOfAsync(
        HttpContext context, Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>? canAccess)
    {
        var tenant = TenantOf(context.Request.Query[QueryName]);
        if (tenant.IsError)
        {
            return tenant.Error!;
        }

        if (canAccess is null)
        {
            return tenant.Value is null ? TenantKey.None : _noRule;
        }

        return await canAccess(context.User, tenant.Value, context.RequestAborted) ? TenantKey.For(tenant.Value) : _refused;
    }

    private static ErrorOr<TenantId?> TenantOf(string? text)
    {
        if (text is null)
        {
            return (TenantId?)null;
        }

        var tenant = TenantId.Create(text);
        return tenant.IsError ? tenant.Error! : tenant.Value;
    }
}
