using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Persistence;

/// <summary>
/// The tenant source of the tenant registry (D391), through <c>UseStoredTenants</c> with its default cache (D412), on a
/// doubled store with the tenants <c>north</c> and <c>south</c>.
/// </summary>
public sealed class StoredTenantSourceUnitTests
{
    private static readonly TenantId _north = new("north");
    private static readonly TenantId _south = new("south");
    private static readonly TenantId _west = new("west");

    private readonly ITenantRegistryStore _store = AStoreOf(_north, _south);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetTenantsAsync_StoredTenants_GivesTheirIdsInTheOrderOfTheStore()
    {
        // Arrange
        await using var provider = Build();

        // Act
        var tenants = await provider.GetRequiredService<ITenantSource>().GetTenantsAsync(Ct);

        // Assert
        Assert.Equal([_north, _south], tenants.Value);
    }

    [Theory]
    [InlineData("north", true)]
    [InlineData("south", true)]
    [InlineData("west", false)]
    public async Task ContainsAsync_Tenant_GivesWhetherTheStoreHasIt(string id, bool expected)
    {
        // Arrange
        await using var provider = Build();

        // Act
        var known = await provider.GetRequiredService<ITenantSource>().ContainsAsync(new TenantId(id), Ct);

        // Assert
        Assert.Equal((id, expected), (id, known.Value));
    }

    [Fact]
    public async Task ContainsAsync_TwoCallsOfAStoredTenant_ReadsTheListOneTimeAndLooksUpNothing_D412()
    {
        // Arrange
        await using var provider = Build();
        var source = provider.GetRequiredService<ITenantSource>();
        await source.ContainsAsync(_north, Ct);

        // Act
        var known = await source.ContainsAsync(_north, Ct);

        // Assert
        Assert.True(known.Value);
        await _store.Received(1).GetTenantsAsync(Ct);
        _ = _store.DidNotReceiveWithAnyArgs().GetTenantAsync(default, Ct);
    }

    [Fact]
    public async Task GetTenantsAsync_ErrorOfTheStore_GivesThatError()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        _store.GetTenantsAsync(Ct).Returns(FailureOr<IReadOnlyList<TenantEntry>>.ForFailure(expected));
        await using var provider = Build();

        // Act
        var tenants = await provider.GetRequiredService<ITenantSource>().GetTenantsAsync(Ct);

        // Assert
        Assert.Same(expected, tenants.Failure);
    }

    [Fact]
    public async Task ContainsAsync_ErrorOfTheLookup_GivesThatError()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        _store.GetTenantAsync(_west, Ct).Returns(FailureOr<TenantEntry?>.ForFailure(expected));
        await using var provider = Build();

        // Act
        var known = await provider.GetRequiredService<ITenantSource>().ContainsAsync(_west, Ct);

        // Assert
        Assert.Same(expected, known.Failure);
    }

    private static TenantEntry AnEntry(TenantId tenant) => new()
    {
        Tenant = tenant,
        DisplayName = null,
        Description = null,
        Revision = 1,
        LastModifiedAtUtc = TestHost.Start.UtcDateTime,
    };

    private static ITenantRegistryStore AStoreOf(params TenantId[] tenants)
    {
        TenantEntry[] entries = [.. tenants.Select(AnEntry)];
        var store = Substitute.For<ITenantRegistryStore>();
        store.GetTenantsAsync(default).ReturnsForAnyArgs(FailureOr<IReadOnlyList<TenantEntry>>.ForValue(entries));
        store.GetTenantAsync(default, default).ReturnsForAnyArgs(FailureOr<TenantEntry?>.ForValue(null));
        return store;
    }

    private ServiceProvider Build()
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false).UseTenantRegistryStore(_ => _store).UseStoredTenants();
        return services.Build();
    }
}
