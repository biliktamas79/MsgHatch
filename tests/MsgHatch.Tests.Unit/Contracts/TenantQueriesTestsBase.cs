using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Contracts;

/// <summary>
/// The use cases of <see cref="ITenantQueries"/> (D394): the pages of the tenants with a limit and a cursor (D377), one
/// tenant, the rules before the store, and a host with no tenant registry store. Each implementation gets them with one
/// subclass that only builds it.
/// </summary>
/// <typeparam name="T">The implementation.</typeparam>
public abstract class TenantQueriesTestsBase<T>
    where T : class, ITenantQueries
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetTenantsAsync_ThreeTenantsAndTheLimit2_GivesTheFirstTwoInTheOrdinalOrderAndTheCursor()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddTenants(services));
        await TenantTestHost.SaveAsync(host.Server, "b", "A", "a");
        var query = new TenantQuery { Limit = 2 };

        // Act
        var page = await host.Service(TenantKey.None).GetTenantsAsync(query, Ct);

        // Assert
        Assert.Equal(new TenantPage([TenantTestHost.AnEntry("A"), TenantTestHost.AnEntry("a")], new TenantId("a")), page.Value);
    }

    [Fact]
    public async Task GetTenantsAsync_AfterTheCursor_GivesTheLastPageWithNoCursor()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddTenants(services));
        await TenantTestHost.SaveAsync(host.Server, "b", "A", "a");
        var query = new TenantQuery { Limit = 2, After = new TenantId("a") };

        // Act
        var page = await host.Service(TenantKey.None).GetTenantsAsync(query, Ct);

        // Assert
        Assert.Equal(new TenantPage([TenantTestHost.AnEntry("b")], Next: null), page.Value);
    }

    [Fact]
    public async Task GetTenantsAsync_ServiceOfATenant_GivesTheTenantsOfTheWholeSystem()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddTenants(services));
        await TenantTestHost.SaveAsync(host.Server, "north", "south");

        // Act
        var page = await host.Service(TenantTestHost.T1).GetTenantsAsync(new TenantQuery {  }, Ct);

        // Assert
        Assert.Equal(new TenantPage([TenantTestHost.AnEntry("north"), TenantTestHost.AnEntry("south")], Next: null), page.Value);
    }

    [Theory]
    [MemberData(nameof(TenantManagementTestRows.LimitRows), MemberType = typeof(TenantManagementTestRows))]
    public async Task GetTenantsAsync_Limit_GivesValidationFailedOutside1To500AndCallsNoStore(int limit, bool valid)
    {
        // Arrange
        var store = TenantTestHost.AStore();
        await using var host = await StartAsync(services => TenantTestHost.AddTenantsOn(services, store));
        var query = new TenantQuery { Limit = limit };

        // Act
        var page = await host.Service(TenantKey.None).GetTenantsAsync(query, Ct);

        // Assert
        Assert.Equal((limit, valid ? null : FailureTypes.ValidationFailed, valid ? 1 : 0), (limit, page.IsFailure ? page.Failure!.Type : null, store.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task GetTenantsAsync_AfterThatIsTheDefaultId_GivesValidationFailedAndCallsNoStore()
    {
        // Arrange
        var store = TenantTestHost.AStore();
        await using var host = await StartAsync(services => TenantTestHost.AddTenantsOn(services, store));
        var query = new TenantQuery { After = default(TenantId) }; // an id with no text

        // Act
        var page = await host.Service(TenantKey.None).GetTenantsAsync(query, Ct);

        // Assert
        Assert.Equal((FailureTypes.ValidationFailed, 0), (page.Failure?.Type, store.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task GetTenantsAsync_HostWithNoTenantRegistryStore_GivesNotFound()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddNoStore(services));

        // Act
        var page = await host.Service(TenantKey.None).GetTenantsAsync(new TenantQuery {  }, Ct);

        // Assert
        Assert.Equal(FailureTypes.NotFound.Code, page.Failure?.Type.Code);
    }

    [Fact]
    public async Task GetTenantsAsync_ErrorOfTheStore_GivesThatErrorType()
    {
        // Arrange
        var store = TenantTestHost.AStore(new Failure(FailureTypes.Unavailable, "The store is not available."));
        await using var host = await StartAsync(services => TenantTestHost.AddTenantsOn(services, store));

        // Act
        var page = await host.Service(TenantKey.None).GetTenantsAsync(new TenantQuery {  }, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable.Code, page.Failure?.Type.Code);
    }

    [Fact]
    public async Task GetTenantAsync_StoredTenant_GivesItsEntry()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddTenants(services));
        var entry = TenantTestHost.AnEntry("Zürich", displayName: "Zürich shops", description: "The shops of the city");
        await host.Server.GetRequiredService<ITenantRegistryStore>().SaveTenantAsync(entry, Ct);

        // Act
        var stored = await host.Service(TenantKey.None).GetTenantAsync(entry.Tenant, Ct);

        // Assert
        Assert.Equal(entry, stored.Value);
    }

    [Fact]
    public async Task GetTenantAsync_UnknownTenant_GivesNotFound()
    {
        // Arrange
        await using var host = await StartAsync(static services => TenantTestHost.AddTenants(services));
        await TenantTestHost.SaveAsync(host.Server, "north");

        // Act
        var stored = await host.Service(TenantKey.None).GetTenantAsync(new TenantId("North"), Ct);

        // Assert
        Assert.Equal(FailureTypes.NotFound.Code, stored.Failure?.Type.Code);
    }

    [Fact]
    public async Task GetTenantAsync_DefaultId_GivesValidationFailedAndCallsNoStore()
    {
        // Arrange
        var store = TenantTestHost.AStore();
        await using var host = await StartAsync(services => TenantTestHost.AddTenantsOn(services, store));
        var tenant = default(TenantId); // an id with no text

        // Act
        var stored = await host.Service(TenantKey.None).GetTenantAsync(tenant, Ct);

        // Assert
        Assert.Equal((FailureTypes.ValidationFailed, 0), (stored.Failure?.Type, store.ReceivedCalls().Count()));
    }

    /// <summary>Starts a host of the implementation, whose server has the services of a test.</summary>
    /// <param name="addServerServices">Adds MsgHatch and the tenant registry store of the test to the server.</param>
    /// <returns>The started host.</returns>
    protected abstract ValueTask<IRegistryQueriesTestHost<T>> StartAsync(Action<IServiceCollection> addServerServices);
}
