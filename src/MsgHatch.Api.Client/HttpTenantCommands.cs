using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Api.Client;

/// <summary>
/// The tenant commands over HTTP (D394). Each command of a tenant key gives the error of
/// <see cref="TenantEntryRules.CheckChange"/>, and each command runs <see cref="TenantEntryRules"/>, with no HTTP call, as the
/// in-process commands do (D234).
/// </summary>
/// <param name="api">The generated client of the routes.</param>
/// <param name="key">The tenant key of the service.</param>
internal sealed class HttpTenantCommands(TenantApi api, TenantKey key) : ITenantCommands
{
    public async ValueTask<FailureOr<TenantEntry>> SaveTenantAsync(TenantEntry entry, CancellationToken ct) =>
        (TenantEntryRules.CheckChange(key) ?? TenantEntryRules.Check(entry)) is { } invalid
            ? invalid
            : ApiResults.One(
                await api.SaveTenantAsync(entry.Tenant.Value, TenantEntryRequest.From(entry), ct).ConfigureAwait(false), static body => body.ToEntry());

    public async ValueTask<Failure?> DeleteTenantAsync(TenantId tenant, CancellationToken ct) =>
        TenantEntryRules.CheckChange(key) ?? TenantEntryRules.Check(tenant) ?? await api.DeleteTenantAsync(tenant.Value, ct).ConfigureAwait(false);
}
