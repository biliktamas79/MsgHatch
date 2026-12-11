using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Api.Client;

/// <summary>
/// The tenant queries over HTTP (D394). Each query runs <see cref="TenantEntryRules"/> first, and gives the error of a rule with
/// no HTTP call (D234). Each tenant key gets the same tenants, because the tenants belong to the whole system.
/// </summary>
/// <param name="api">The generated client of the routes.</param>
internal sealed class HttpTenantQueries(TenantApi api) : ITenantQueries
{
    public async ValueTask<FailureOr<TenantPage>> GetTenantsAsync(TenantQuery query, CancellationToken ct) =>
        TenantEntryRules.Check(query) is { } invalid
            ? invalid
            : ApiResults.One(await api.GetTenantsAsync(query.Limit, query.After?.Value, ct).ConfigureAwait(false), static body => body.ToPage());

    public async ValueTask<FailureOr<TenantEntry>> GetTenantAsync(TenantId tenant, CancellationToken ct) =>
        TenantEntryRules.Check(tenant) is { } invalid
            ? invalid
            : ApiResults.One(await api.GetTenantAsync(tenant.Value, ct).ConfigureAwait(false), static body => body.ToEntry());
}
