using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using NSubstitute;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>The server services of the tests of the tenant queries and commands (D394), and their test data.</summary>
public static class TenantTestHost
{
    public static readonly TenantKey T1 = TenantKey.For(new TenantId("t1"));

    public static DateTime Now => TestHost.Start.UtcDateTime;

    /// <summary>Adds MsgHatch with the in-memory stores, so with the in-memory tenant registry store, and a fake clock.</summary>
    public static MsgHatchBuilder AddTenants(IServiceCollection services) => AddClock(services).AddMsgHatch().UseInMemoryStores();

    /// <summary>Adds MsgHatch with a tenant registry store of the test, and a fake clock.</summary>
    public static MsgHatchBuilder AddTenantsOn(IServiceCollection services, ITenantRegistryStore store) =>
        AddClock(services).AddMsgHatch().UseTenantRegistryStore(_ => store);

    /// <summary>Adds MsgHatch with no tenant registry store.</summary>
    public static MsgHatchBuilder AddNoStore(IServiceCollection services) => AddClock(services).AddMsgHatch();

    public static TenantEntry AnEntry(string id, int revision = 1, string? displayName = "Shops", string? description = null) =>
        new() { Tenant = new TenantId(id), DisplayName = displayName, Description = description, Revision = revision, LastModifiedAtUtc = Now };

    /// <summary>Saves a tenant with the revision 1 for each id into the tenant registry store of the server.</summary>
    public static async Task SaveAsync(IServiceProvider server, params string[] ids)
    {
        var store = server.GetRequiredService<ITenantRegistryStore>();
        foreach (var id in ids)
        {
            await store.SaveTenantAsync(AnEntry(id), TestContext.Current.CancellationToken);
        }
    }

    /// <summary>A store with no tenant, or that gives the error for each call.</summary>
    public static ITenantRegistryStore AStore(Failure? error = null)
    {
        var store = Substitute.For<ITenantRegistryStore>();
        store.GetTenantsAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(
            error is null ? FailureOr<IReadOnlyList<TenantEntry>>.ForValue([]) : FailureOr<IReadOnlyList<TenantEntry>>.ForFailure(error)));
        store.GetTenantAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(
            error is null ? FailureOr<TenantEntry?>.ForValue(null) : FailureOr<TenantEntry?>.ForFailure(error)));
        store.SaveTenantAsync(default!, default).ReturnsForAnyArgs(ValueTask.FromResult(error));
        store.DeleteTenantAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult(error));
        return store;
    }

    private static IServiceCollection AddClock(IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Singleton<TimeProvider>(TestHost.NewFakeTime()));
        return services;
    }
}
