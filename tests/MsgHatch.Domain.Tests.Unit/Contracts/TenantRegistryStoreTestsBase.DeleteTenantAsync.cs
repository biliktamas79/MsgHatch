namespace MsgHatch.Domain.Tests.Unit.Contracts;

public abstract partial class TenantRegistryStoreTestsBase<TStore>
{
    [Fact]
    public async Task DeleteTenantAsync_UnknownTenant_Succeeds()
    {
        // Arrange

        // Act
        var error = await Store.DeleteTenantAsync(North, Ct);

        // Assert
        Assert.Null(error);
    }

    [Fact]
    public async Task DeleteTenantAsync_OneOfTwoTenants_DeletesOnlyThatTenant()
    {
        // Arrange
        var south = ATenantEntry(South, displayName: "South shops");
        await Store.SaveTenantAsync(ATenantEntry(North), Ct);
        await Store.SaveTenantAsync(south, Ct);

        // Act
        var error = await Store.DeleteTenantAsync(North, Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal([south], await AllAsync());
    }
}
