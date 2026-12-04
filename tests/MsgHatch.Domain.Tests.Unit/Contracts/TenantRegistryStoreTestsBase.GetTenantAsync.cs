using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Tests.Unit.Contracts;

public abstract partial class TenantRegistryStoreTestsBase<TStore>
{
    [Fact]
    public async Task GetTenantAsync_UnknownId_GivesNull()
    {
        // Arrange
        await Store.SaveTenantAsync(ATenantEntry(North), Ct);

        // Act
        var entry = await Store.GetTenantAsync(South, Ct);

        // Assert
        Assert.Equal((false, (object?)null), (entry.IsError, entry.Value));
    }

    [Fact]
    public async Task GetTenantAsync_IdThatDiffersOnlyInCase_GivesNull()
    {
        // Arrange
        await Store.SaveTenantAsync(ATenantEntry(North), Ct);

        // Act
        var entry = await Store.GetTenantAsync(new TenantId("NORTH"), Ct);

        // Assert
        Assert.Null(entry.Value);
    }
}
