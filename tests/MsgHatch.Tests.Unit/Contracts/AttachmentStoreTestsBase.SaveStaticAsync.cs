using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Tests.Unit.Contracts;

/// <summary>The static versions of D615 and their purge of D616.</summary>
public abstract partial class AttachmentStoreTestsBase<TStore>
{
    protected static AttachmentSource Terms { get; } = new(null, null, "en", "terms.pdf");

    protected static ReadOnlyMemory<byte> Def => "def"u8.ToArray();

    [Theory]
    [MemberData(nameof(AttachmentStoreTestRows.StaticKeyRows), MemberType = typeof(AttachmentStoreTestRows))]
    public async Task SaveStaticAsync_Source_GivesTheKeyOfItsStoreCompanyLanguageAndNameWithVersion1_D615(
        string row, string? tenant, string? company, string language, string expected)
    {
        // Arrange
        var source = new AttachmentSource(tenant is null ? null : new TenantId(tenant), company, language, "terms.pdf");

        // Act
        var key = await Store.SaveStaticAsync(source, Abc, Ct);

        // Assert
        Assert.Equal((row, expected), (row, key.Value));
    }

    [Theory]
    [MemberData(nameof(AttachmentStoreTestRows.StaticKeyRows), MemberType = typeof(AttachmentStoreTestRows))]
    public async Task OpenReadAsync_KeyOfTheSaveOfASource_GivesTheBytes_D615(
        string row, string? tenant, string? company, string language, string key)
    {
        // Arrange
        await Store.SaveStaticAsync(new AttachmentSource(tenant is null ? null : new TenantId(tenant), company, language, "terms.pdf"), Abc, Ct);

        // Act
        var stream = await Store.OpenReadAsync(key, Ct);

        // Assert
        Assert.Equal((row, null), (row, stream.Failure?.Type));
        Assert.Equal("abc"u8.ToArray(), await BytesOfAsync(stream.Value));
    }

    [Fact]
    public async Task SaveStaticAsync_SameContentTwoTimes_GivesTheSameVersion_D615()
    {
        // Arrange
        var first = await Store.SaveStaticAsync(Terms, "abc"u8.ToArray(), Ct);

        // Act
        var second = await Store.SaveStaticAsync(Terms, "abc"u8.ToArray(), Ct);

        // Assert
        Assert.Equal(("static/shared/en.terms.pdf/1", "static/shared/en.terms.pdf/1"), (first.Value, second.Value));
    }

    [Fact]
    public async Task SaveStaticAsync_OtherContent_GivesTheNextVersionAndKeepsTheVersionBefore_D615()
    {
        // Arrange
        var first = (await Store.SaveStaticAsync(Terms, Abc, Ct)).Value;

        // Act
        var second = await Store.SaveStaticAsync(Terms, Def, Ct);

        // Assert
        Assert.Equal("static/shared/en.terms.pdf/2", second.Value);
        Assert.Equal("abc"u8.ToArray(), await BytesOfAsync((await Store.OpenReadAsync(first, Ct)).Value));
        Assert.Equal("def"u8.ToArray(), await BytesOfAsync((await Store.OpenReadAsync(second.Value, Ct)).Value));
    }

    [Fact]
    public async Task SaveStaticAsync_ContentOfAVersionBeforeTheNewest_GivesANewVersion_D615()
    {
        // Arrange
        await Store.SaveStaticAsync(Terms, Abc, Ct);
        await Store.SaveStaticAsync(Terms, Def, Ct);

        // Act
        var key = await Store.SaveStaticAsync(Terms, Abc, Ct);

        // Assert
        Assert.Equal("static/shared/en.terms.pdf/3", key.Value);
    }

    [Fact]
    public async Task SaveStaticAsync_TwoParallelSavesOfNewContent_GiveOneVersion_D615()
    {
        // Act
        var keys = await Task.WhenAll(
            Task.Run(async () => (await Store.SaveStaticAsync(Terms, Abc, Ct)).Value, Ct),
            Task.Run(async () => (await Store.SaveStaticAsync(Terms, Abc, Ct)).Value, Ct));

        // Assert
        Assert.Equal(["static/shared/en.terms.pdf/1", "static/shared/en.terms.pdf/1"], keys);
        Assert.Equal(FailureTypes.NotFound, await ErrorTypeOfAsync("static/shared/en.terms.pdf/2"));
    }

    [Theory]
    [MemberData(nameof(AttachmentStoreTestRows.InvalidSourceRows), MemberType = typeof(AttachmentStoreTestRows))]
    public async Task SaveStaticAsync_SourceThatBreaksARule_GivesValidationFailed_D615(string row, AttachmentSource source)
    {
        // Act
        var key = await Store.SaveStaticAsync(source, Abc, Ct); // the source breaks the rule of the row

        // Assert
        Assert.Equal((row, FailureTypes.ValidationFailed), (row, key.Failure?.Type));
    }

    [Fact]
    public async Task PurgeAsync_ThreeVersions_DeletesOnlyTheVersionWhoseNextVersionWasWrittenAtOrBeforeTheCutoff_D616()
    {
        // Arrange
        var keys = await ThreeVersionsOneDayApartAsync();
        var cutoff = TestHost.Start.UtcDateTime.AddDays(1); // the write time of version 2

        // Act
        var deleted = await Store.PurgeAsync(cutoff, Ct);

        // Assert
        Assert.Equal(
            (1, FailureTypes.NotFound, (FailureType?)null, (FailureType?)null),
            (deleted.Value.StaticVersions, await ErrorTypeOfAsync(keys[0]), await ErrorTypeOfAsync(keys[1]), await ErrorTypeOfAsync(keys[2])));
    }

    [Fact]
    public async Task PurgeAsync_CutoffOneTickBeforeTheWriteTimeOfTheClock_KeepsTheVersion_D616()
    {
        // Arrange
        var keys = await ThreeVersionsOneDayApartAsync();
        var cutoff = TestHost.Start.UtcDateTime.AddDays(1).AddTicks(-1); // one tick before the write time of version 2

        // Act
        var deleted = await Store.PurgeAsync(cutoff, Ct);

        // Assert
        Assert.Equal((0, (FailureType?)null), (deleted.Value.StaticVersions, await ErrorTypeOfAsync(keys[0])));
    }

    [Fact]
    public async Task PurgeAsync_AllVersionsBeforeTheCutoff_KeepsTheHighestVersionAndGivesNoNumberASecondTime_D616()
    {
        // Arrange
        var keys = await ThreeVersionsOneDayApartAsync();
        var deleted = await Store.PurgeAsync(TestHost.Start.UtcDateTime.AddDays(30), Ct);

        // Act
        var sameAsTheHighest = await Store.SaveStaticAsync(Terms, "ghi"u8.ToArray(), Ct);
        var newContent = await Store.SaveStaticAsync(Terms, "jkl"u8.ToArray(), Ct);

        // Assert
        Assert.Equal(
            (2, (FailureType?)null, keys[2], "static/shared/en.terms.pdf/4"),
            (deleted.Value.StaticVersions, await ErrorTypeOfAsync(keys[2]), sameAsTheHighest.Value, newContent.Value));
    }

    [Fact]
    public async Task PurgeAsync_OnlyOneStaticVersion_KeepsItBecauseTheDayPurgeSkipsTheStaticFolder_D616()
    {
        // Arrange
        var key = (await Store.SaveStaticAsync(Terms, Abc, Ct)).Value;

        // Act
        var deleted = await Store.PurgeAsync(TestHost.Start.UtcDateTime.AddDays(30), Ct);

        // Assert
        Assert.Equal((new DeletedAttachments(0, 0), (FailureType?)null), (deleted.Value, await ErrorTypeOfAsync(key)));
    }

    /// <summary>Saves the versions 1, 2, and 3 of <see cref="Terms"/> with the contents abc, def, and ghi, one day of the clock apart from its start.</summary>
    protected async Task<string[]> ThreeVersionsOneDayApartAsync()
    {
        var first = (await Store.SaveStaticAsync(Terms, Abc, Ct)).Value;
        Time.Advance(TimeSpan.FromDays(1));
        var second = (await Store.SaveStaticAsync(Terms, Def, Ct)).Value;
        Time.Advance(TimeSpan.FromDays(1));
        var third = (await Store.SaveStaticAsync(Terms, "ghi"u8.ToArray(), Ct)).Value;
        return [first, second, third];
    }
}
