using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The in-process tenant queries and commands (D394) on the registered <see cref="ITenantRegistryStore"/>. Each call runs
/// <see cref="TenantEntryRules"/> first, and each command of a tenant key gives <see cref="FailureTypes.Rejected"/> before that,
/// because the tenants belong to the whole system. With no store, each call gives <see cref="FailureTypes.NotFound"/>, as the
/// registry commands do with no writer (D284). A save gives the entry the next revision and the time of
/// <see cref="TimeProvider"/>.
/// </summary>
// ponytail: a page reads all tenants of the store, add a page read to the store when a registry has many thousand tenants
internal sealed class TenantManager(TenantKey key, ITenantRegistryStore? store, TimeProvider time) : ITenantQueries, ITenantCommands
{
    public static TenantManager Create(IServiceProvider services, TenantKey key) =>
        new(key, services.GetService<ITenantRegistryStore>(), services.GetRequiredService<TimeProvider>());

    public async ValueTask<FailureOr<TenantPage>> GetTenantsAsync(TenantQuery query, CancellationToken ct)
    {
        if (TenantEntryRules.Check(query) is { } invalid)
        {
            return invalid;
        }

        if (store is null)
        {
            return NoStore();
        }

        var tenants = await store.GetTenantsAsync(ct);
        return tenants.IsFailure ? tenants.Failure! : TenantPage.Of(tenants.Value, query);
    }

    public async ValueTask<FailureOr<TenantEntry>> GetTenantAsync(TenantId tenant, CancellationToken ct)
    {
        if ((TenantEntryRules.Check(tenant) ?? (store is null ? NoStore() : null)) is { } refused)
        {
            return refused;
        }

        var entry = await store!.GetTenantAsync(tenant, ct);
        return entry.IsFailure ? entry.Failure!
            : entry.Value is { } found ? found
            : new Failure(FailureTypes.NotFound, $"The tenant registry has no tenant {tenant.Value}.");
    }

    public async ValueTask<FailureOr<TenantEntry>> SaveTenantAsync(TenantEntry entry, CancellationToken ct)
    {
        if ((TenantEntryRules.CheckChange(key) ?? TenantEntryRules.Check(entry) ?? (store is null ? NoStore() : null)) is { } refused)
        {
            return refused;
        }

        var saved = entry with { Revision = entry.Revision + 1, LastModifiedAtUtc = time.GetUtcNowDateTime() };
        var error = await store!.SaveTenantAsync(saved, ct);
        return error is null ? saved : error;
    }

    public async ValueTask<Failure?> DeleteTenantAsync(TenantId tenant, CancellationToken ct) =>
        (TenantEntryRules.CheckChange(key) ?? TenantEntryRules.Check(tenant) ?? (store is null ? NoStore() : null))
        ?? await store!.DeleteTenantAsync(tenant, ct);

    private static Failure NoStore() =>
        new(FailureTypes.NotFound, "The host has no tenant registry store, so it cannot read or change the tenants (D394). Call a store setup method that registers one, for example UseInMemoryStores, or call UseTenantRegistryStore.");
}
