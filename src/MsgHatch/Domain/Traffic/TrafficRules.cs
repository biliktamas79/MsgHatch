using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The stateless rules of a traffic watch (D344). A rule that fails gives <see cref="FailureTypes.ValidationFailed"/>. The rules
/// need no monitor, so the hub and a client run them before a call (D234).
/// </summary>
public static class TrafficRules
{
    /// <summary>Checks the ids of a scope.</summary>
    /// <param name="tenant">The tenant, or null for the traffic with no tenant.</param>
    /// <param name="company">The company, or null for the whole tenant.</param>
    /// <returns>Null for a valid scope, or the error of the first id that is not valid.</returns>
    public static Failure? CheckScope(string? tenant, string? company) =>
        tenant is not null && TenantId.Create(tenant) is { IsFailure: true } badTenant ? badTenant.Failure
        : company is not null && CompanyId.Create(company) is { IsFailure: true } badCompany ? badCompany.Failure
        : null;
}
