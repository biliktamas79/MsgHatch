using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Domain.Tests.Unit.Persistence;

/// <summary>The tenant source of the tenant registry (D391), through <c>UseStoredTenants</c>, on a doubled store.</summary>
public sealed class StoredTenantSourceUnitTests
{
    private static readonly TenantId _north = new("north");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ContainsAsync_StoredOrUnknownTenant_CallsGetTenantAsyncAndNeverGetTenantsAsync(bool stored)
    {
        // Arrange
        var store = Substitute.For<ITenantRegistryStore>();
        store.GetTenantAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<TenantEntry?>.ForValue(stored ? AnEntry(_north) : null)));
        await using var provider = BuildWith(store);

        // Act
        var known = await provider.GetRequiredService<ITenantSource>().ContainsAsync(_north, Ct);

        // Assert
        Assert.Equal(stored, known.Value);
        await store.Received(1).GetTenantAsync(_north, Ct);
        _ = store.DidNotReceiveWithAnyArgs().GetTenantsAsync(Ct);
    }

    [Fact]
    public async Task GetTenantsAsync_EntriesInTheOrdinalOrder_GivesTheirIdsInThatOrder()
    {
        // Arrange
        var store = Substitute.For<ITenantRegistryStore>();
        store.GetTenantsAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<IReadOnlyList<TenantEntry>>.ForValue(
            [AnEntry(new TenantId("B")), AnEntry(new TenantId("a")), AnEntry(new TenantId("b"))])));
        await using var provider = BuildWith(store);

        // Act
        var tenants = await provider.GetRequiredService<ITenantSource>().GetTenantsAsync(Ct);

        // Assert
        Assert.Equal([new TenantId("B"), new TenantId("a"), new TenantId("b")], tenants.Value);
    }

    [Fact]
    public async Task GetTenantsAsync_ErrorOfTheStore_GivesThatError()
    {
        // Arrange
        var expected = new Error(Errors.Unavailable);
        var store = Substitute.For<ITenantRegistryStore>();
        store.GetTenantsAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<IReadOnlyList<TenantEntry>>.ForError(expected)));
        await using var provider = BuildWith(store);

        // Act
        var tenants = await provider.GetRequiredService<ITenantSource>().GetTenantsAsync(Ct);

        // Assert
        Assert.Same(expected, tenants.Error);
    }

    [Fact]
    public async Task ContainsAsync_ErrorOfTheStore_GivesThatError()
    {
        // Arrange
        var expected = new Error(Errors.Unavailable);
        var store = Substitute.For<ITenantRegistryStore>();
        store.GetTenantAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<TenantEntry?>.ForError(expected)));
        await using var provider = BuildWith(store);

        // Act
        var known = await provider.GetRequiredService<ITenantSource>().ContainsAsync(_north, Ct);

        // Assert
        Assert.Same(expected, known.Error);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TenantEntry AnEntry(TenantId tenant) => new(tenant, DisplayName: null, Description: null, 1, TestHost.Start.UtcDateTime);

    private static ServiceProvider BuildWith(ITenantRegistryStore store)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false).UseTenantRegistryStore(_ => store).UseStoredTenants();
        return services.Build();
    }
}
