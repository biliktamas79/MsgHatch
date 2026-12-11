using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch;

/// <summary>
/// The tenant of a request of a management route (D369, D370): the query value <c>tenantId</c>, which the access rule of the
/// host must allow, and the <see cref="ITenantSource"/> of the host must have, before a keyed resolve. So an unknown tenant
/// makes no keyed singleton and no file. The <c>.AspNetCore</c> packages of the management APIs compile this file.
/// </summary>
internal static class TenantRequests
{
    public const string QueryName = "tenantId";

    private static readonly Failure _noRule = new(
        FailureTypes.Rejected, "The host has no access rule, so a request must have no tenantId (D369). Set CanAccess of the endpoint options to allow a tenantId.");
    private static readonly Failure _refused = new(FailureTypes.Rejected, "The access rule of the host does not allow this tenant.");

    /// <summary>
    /// Gives the tenant key of a request. A <c>tenantId</c> that is not valid, or two <c>tenantId</c> values, give
    /// <see cref="FailureTypes.ValidationFailed"/> before the rule (D385). With no rule, a <c>tenantId</c> gives <see cref="FailureTypes.Rejected"/>. With a rule, each request asks
    /// it, also a request with no tenant, and a refusal gives <see cref="FailureTypes.Rejected"/>. A tenant that
    /// <see cref="ITenantSource.ContainsAsync"/> of the host does not find gives <see cref="FailureTypes.NotFound"/>, and an error of
    /// the source gives that error.
    /// </summary>
    public static async ValueTask<FailureOr<TenantKey>> KeyOfAsync(
        HttpContext context, Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>? canAccess)
    {
        var tenant = TenantOf(context.Request.Query[QueryName]);
        if (tenant.IsFailure)
        {
            return tenant.Failure!;
        }

        if (canAccess is null)
        {
            return tenant.Value is null ? TenantKey.None : _noRule;
        }

        if (!await canAccess(context.User, tenant.Value, context.RequestAborted))
        {
            return _refused;
        }

        return tenant.Value is { } id ? await KnownKeyAsync(context, id) : TenantKey.None;
    }

    /// <summary>
    /// Gives the key of a tenant that <see cref="ITenantSource.ContainsAsync"/> of the host finds. A host with no tenant source
    /// gets the key with no call. An unknown tenant gives <see cref="FailureTypes.NotFound"/>, and an error of the source gives that
    /// error. The <c>/me</c> routes call it with the tenant of the signed-in user (D502).
    /// </summary>
    public static async ValueTask<FailureOr<TenantKey>> KnownKeyAsync(HttpContext context, TenantId tenant)
    {
        if (context.RequestServices.GetService<ITenantSource>() is not { } source)
        {
            return TenantKey.For(tenant);
        }

        var known = await source.ContainsAsync(tenant, context.RequestAborted);
        return known.IsFailure ? known.Failure!
            : known.Value ? TenantKey.For(tenant)
            : new Failure(FailureTypes.NotFound, $"The tenant source of the host has no tenant {tenant.Value}.");
    }

    private static FailureOr<TenantId?> TenantOf(StringValues values)
    {
        if (values.Count > 1)
        {
            return new Failure(FailureTypes.ValidationFailed, $"A request must have at most one tenantId. It has {values.Count}.");
        }

        if (values.Count == 0)
        {
            return (TenantId?)null;
        }

        var tenant = TenantId.Create(values[0]);
        return tenant.IsFailure ? tenant.Failure! : tenant.Value;
    }
}
