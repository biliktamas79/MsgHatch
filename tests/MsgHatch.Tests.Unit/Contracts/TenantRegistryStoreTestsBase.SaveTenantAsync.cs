using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Tests.Unit.Contracts;

public abstract partial class TenantRegistryStoreTestsBase<TStore>
{
    [Fact]
    public async Task SaveTenantAsync_NewEntryWithRevision1_StoresIt()
    {
        // Arrange
        var entry = ATenantEntry(revision: 1, description: "The shops of the north");

        // Act
        var error = await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal(entry, await StoredAsync(North));
    }

    [Theory]
    [MemberData(nameof(RegistrySettingsStoreTestRows.NewEntryRevisionRows), MemberType = typeof(RegistrySettingsStoreTestRows))]
    public async Task SaveTenantAsync_NewEntry_SavesOnlyTheRevision1(int revision, int? expectedCode)
    {
        // Arrange
        var entry = ATenantEntry(revision: revision);

        // Act
        var error = await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal(expectedCode, error?.Type.Code);
    }

    [Theory]
    [MemberData(nameof(RegistrySettingsStoreTestRows.UpdateRevisionRows), MemberType = typeof(RegistrySettingsStoreTestRows))]
    public async Task SaveTenantAsync_StoredRevision1_SavesOnlyTheRevision2(int revision, int? expectedCode)
    {
        // Arrange
        await Store.SaveTenantAsync(ATenantEntry(revision: 1), Ct);
        var entry = ATenantEntry(revision: revision, displayName: "New");

        // Act
        var error = await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal(expectedCode, error?.Type.Code);
    }

    [Fact]
    public async Task SaveTenantAsync_StoredRevisionPlus1_ReplacesTheEntry()
    {
        // Arrange
        await Store.SaveTenantAsync(ATenantEntry(revision: 1), Ct);
        Time.Advance(TimeSpan.FromMinutes(1));
        var update = ATenantEntry(revision: 2, displayName: null, description: "Changed");

        // Act
        var error = await Store.SaveTenantAsync(update, Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal(update, await StoredAsync(North));
    }

    [Fact]
    public async Task SaveTenantAsync_Conflict_KeepsTheStoredEntry()
    {
        // Arrange
        var stored = ATenantEntry(revision: 1);
        await Store.SaveTenantAsync(stored, Ct);
        var other = ATenantEntry(revision: 1, displayName: "Other");

        // Act
        var error = await Store.SaveTenantAsync(other, Ct);

        // Assert
        Assert.Equal(FailureTypes.Conflict, error?.Type);
        Assert.Equal(stored, await StoredAsync(North));
    }

    [Fact]
    public async Task SaveTenantAsync_NewEntryAfterADelete_StartsAtTheRevision1Again()
    {
        // Arrange
        await Store.SaveTenantAsync(ATenantEntry(revision: 1), Ct);
        await Store.SaveTenantAsync(ATenantEntry(revision: 2), Ct);
        await Store.DeleteTenantAsync(North, Ct);
        var entry = ATenantEntry(revision: 1, displayName: "Again");

        // Act
        var error = await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal(entry, await StoredAsync(North));
    }

    [Theory]
    [MemberData(nameof(TenantRegistryStoreTestRows.IdRows), MemberType = typeof(TenantRegistryStoreTestRows))]
    public async Task SaveTenantAsync_IdThatAFileNameEscapesOrWithAnAccentedLetter_RoundTrips(string row, string id)
    {
        // Arrange
        var tenant = new TenantId(id);
        var entry = ATenantEntry(tenant);

        // Act
        var error = await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal((row, (Failure?)null, entry, entry), (row, error, await StoredAsync(tenant), Assert.Single(await AllAsync())));
    }

    [Theory]
    [MemberData(nameof(RegistrySettingsStoreTestRows.TextRows), MemberType = typeof(RegistrySettingsStoreTestRows))]
    public async Task SaveTenantAsync_DisplayNameAndDescription_RoundTrip(string? displayName, string? description)
    {
        // Arrange
        var entry = ATenantEntry(displayName: displayName, description: description);

        // Act
        await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal(entry, await StoredAsync(North));
    }

    [Fact]
    public async Task SaveTenantAsync_TwoIdsThatDifferOnlyInCase_KeepsTwoEntries()
    {
        // Arrange
        var upper = ATenantEntry(new TenantId("North"), displayName: "Upper");
        var lower = ATenantEntry(North, displayName: "Lower");
        await Store.SaveTenantAsync(upper, Ct);

        // Act
        var error = await Store.SaveTenantAsync(lower, Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal([upper, lower], await AllAsync());
    }
}
