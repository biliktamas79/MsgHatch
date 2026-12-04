using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Domain.Tests.Unit.Contracts;

/// <summary>
/// The use cases of <see cref="ITenantCommands"/> (D394, D395): the save with the expected revision and the delete, the
/// rules before the store, <see cref="Errors.Rejected"/> for the commands of a tenant key, and a host with no tenant registry
/// store. Each implementation gets them with one subclass that only builds it.
/// </summary>
/// <typeparam name="T">The implementation.</typeparam>
public abstract class TenantCommandsTestsBase<T>
    where T : class, ITenantCommands
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SaveTenantAsync_NewTenant_GivesTheRevision1AndTheTimeOfTheServer()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddTenants(services));
        var entry = new TenantEntry(new TenantId("Zürich"), "Zürich shops", "The shops of the city", Revision: 0, DateTime.MinValue);

        // Act
        var saved = await host.Service(TenantKey.None).SaveTenantAsync(entry, Ct);

        // Assert
        var expected = entry with { Revision = 1, LastModifiedAtUtc = TenantTestHost.Now };
        Assert.Equal((expected, expected), (saved.Value, (await host.Server.GetRequiredService<ITenantRegistryStore>().GetTenantAsync(entry.Tenant, Ct)).Value));
    }

    [Fact]
    public async Task SaveTenantAsync_StoredRevision1_GivesTheRevision2()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddTenants(services));
        await TenantTestHost.SaveAsync(host.Server, "north");
        var entry = TenantTestHost.AnEntry("north", revision: 1, displayName: null);

        // Act
        var saved = await host.Service(TenantKey.None).SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal(entry with { Revision = 2 }, saved.Value);
    }

    [Fact]
    public async Task SaveTenantAsync_ExpectedRevisionThatIsNotStored_GivesConflict()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddTenants(services));
        await TenantTestHost.SaveAsync(host.Server, "north");
        var entry = TenantTestHost.AnEntry("north", revision: 0); // a new tenant that exists

        // Act
        var saved = await host.Service(TenantKey.None).SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal(Errors.Conflict.Code, saved.Error?.Type.Code);
    }

    [Theory]
    [MemberData(nameof(TenantManagementTestRows.InvalidEntryRows), MemberType = typeof(TenantManagementTestRows))]
    public async Task SaveTenantAsync_EntryThatBreaksARule_GivesValidationFailedAndCallsNoStore(string row, TenantEntry entry)
    {
        // Arrange
        var store = TenantTestHost.AStore();
        await using var host = await StartAsync(services => TenantTestHost.AddTenantsOn(services, store));

        // Act
        var saved = await host.Service(TenantKey.None).SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal((row, Errors.ValidationFailed.Code, 0), (row, saved.Error?.Type.Code, store.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task SaveTenantAsync_CommandsOfATenant_GiveRejectedAndCallNoStore()
    {
        // Arrange
        var store = TenantTestHost.AStore();
        await using var host = await StartAsync(services => TenantTestHost.AddTenantsOn(services, store));
        var entry = TenantTestHost.AnEntry("north", revision: 0);

        // Act
        var saved = await host.Service(TenantTestHost.T1).SaveTenantAsync(entry, Ct); // the tenants belong to the whole system

        // Assert
        Assert.Equal((Errors.Rejected.Code, 0), (saved.Error?.Type.Code, store.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task DeleteTenantAsync_CommandsOfATenant_GiveRejectedAndCallNoStore()
    {
        // Arrange
        var store = TenantTestHost.AStore();
        await using var host = await StartAsync(services => TenantTestHost.AddTenantsOn(services, store));

        // Act
        var error = await host.Service(TenantTestHost.T1).DeleteTenantAsync(new TenantId("north"), Ct); // the tenants belong to the whole system

        // Assert
        Assert.Equal((Errors.Rejected.Code, 0), (error?.Type.Code, store.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task SaveTenantAsync_HostWithNoTenantRegistryStore_GivesNotFound()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddNoStore(services));

        // Act
        var saved = await host.Service(TenantKey.None).SaveTenantAsync(TenantTestHost.AnEntry("north", revision: 0), Ct);

        // Assert
        Assert.Equal(Errors.NotFound.Code, saved.Error?.Type.Code);
    }

    [Fact]
    public async Task DeleteTenantAsync_HostWithNoTenantRegistryStore_GivesNotFound()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddNoStore(services));

        // Act
        var error = await host.Service(TenantKey.None).DeleteTenantAsync(new TenantId("north"), Ct);

        // Assert
        Assert.Equal(Errors.NotFound.Code, error?.Type.Code);
    }

    [Fact]
    public async Task DeleteTenantAsync_OneOfTwoTenants_DeletesOnlyItsEntry_D395()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddTenants(services));
        await TenantTestHost.SaveAsync(host.Server, "north", "south");

        // Act
        var error = await host.Service(TenantKey.None).DeleteTenantAsync(new TenantId("north"), Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal([TenantTestHost.AnEntry("south")], (await host.Server.GetRequiredService<ITenantRegistryStore>().GetTenantsAsync(Ct)).Value);
    }

    [Fact]
    public async Task DeleteTenantAsync_UnknownTenant_Succeeds()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddTenants(services));

        // Act
        var error = await host.Service(TenantKey.None).DeleteTenantAsync(new TenantId("north"), Ct);

        // Assert
        Assert.Null(error);
    }

    [Fact]
    public async Task DeleteTenantAsync_DefaultId_GivesValidationFailedAndCallsNoStore()
    {
        // Arrange
        var store = TenantTestHost.AStore();
        await using var host = await StartAsync(services => TenantTestHost.AddTenantsOn(services, store));
        var tenant = default(TenantId); // an id with no text

        // Act
        var error = await host.Service(TenantKey.None).DeleteTenantAsync(tenant, Ct);

        // Assert
        Assert.Equal((Errors.ValidationFailed.Code, 0), (error?.Type.Code, store.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task SaveTenantAsync_ErrorOfTheStore_GivesThatErrorType()
    {
        // Arrange
        var store = TenantTestHost.AStore(new Error(Errors.Unavailable, "The store is not available."));
        await using var host = await StartAsync(services => TenantTestHost.AddTenantsOn(services, store));

        // Act
        var saved = await host.Service(TenantKey.None).SaveTenantAsync(TenantTestHost.AnEntry("north", revision: 0), Ct);

        // Assert
        Assert.Equal(Errors.Unavailable.Code, saved.Error?.Type.Code);
    }

    /// <summary>Starts a host of the implementation, whose server has the services of a test.</summary>
    /// <param name="addServerServices">Adds MsgHatch and the tenant registry store of the test to the server.</param>
    /// <returns>The started host.</returns>
    protected abstract ValueTask<IRegistryQueriesTestHost<T>> StartAsync(Action<IServiceCollection> addServerServices);
}

/// <summary>The rows of the data-driven tests of the tenant queries and commands. A generic class has no static members (CA1000).</summary>
public static class TenantManagementTestRows
{
    public static TheoryData<int, bool> LimitRows => new()
    {
        { 0, false },
        { 1, true },
        { 500, true },
        { 501, false },
    };

    public static TheoryData<string, TenantEntry> InvalidEntryRows => new()
    {
        { "display name of 201 characters", TenantTestHost.AnEntry("north", revision: 0, displayName: new string('d', 201)) },
        { "description with only white space", TenantTestHost.AnEntry("north", revision: 0, description: "  ") },
        { "revision -1", TenantTestHost.AnEntry("north", revision: -1) },
        { "default tenant", TenantTestHost.AnEntry("north", revision: 0) with { Tenant = default } },
    };
}
