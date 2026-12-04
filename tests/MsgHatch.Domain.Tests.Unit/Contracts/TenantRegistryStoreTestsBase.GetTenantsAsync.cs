namespace MsgHatch.Domain.Tests.Unit.Contracts;

public abstract partial class TenantRegistryStoreTestsBase<TStore>
{
    [Fact]
    public async Task GetTenantsAsync_NoEntry_GivesAnEmptyList()
    {
        // Arrange

        // Act
        var tenants = await Store.GetTenantsAsync(Ct);

        // Assert
        Assert.Empty(tenants.Value);
    }

    [Fact]
    public async Task GetTenantsAsync_FourEntries_GivesTheOrdinalOrderOfTheIds()
    {
        // Arrange
        await SaveEntriesOfAsync("b", "Zürich", "a", "B");

        // Act
        var tenants = await Store.GetTenantsAsync(Ct);

        // Assert
        Assert.Equal(["B", "Zürich", "a", "b"], tenants.Value.Select(static entry => entry.Tenant.Value));
    }
}
