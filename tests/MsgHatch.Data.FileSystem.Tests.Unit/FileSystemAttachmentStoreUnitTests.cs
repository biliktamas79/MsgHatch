using Microsoft.Extensions.Time.Testing;
using MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Data.FileSystem.Tests.Unit;

public sealed class FileSystemAttachmentStoreUnitTests : AttachmentStoreTestsBase<FileSystemAttachmentStore>
{
    private readonly AttachmentFolder _folder;

    public FileSystemAttachmentStoreUnitTests()
        : this(new AttachmentFolder(), TestHost.NewFakeTime())
    {
    }

    private FileSystemAttachmentStoreUnitTests(AttachmentFolder folder, FakeTimeProvider time)
        : base(new FileSystemAttachmentStore(folder.RootPath, time), time, folder)
    {
        _folder = folder;
    }

    public static TheoryData<string, int, FailureType?, int> TenantNameLengthRows => new()
    {
        { "255 characters", 255, null, 1 },
        { "256 characters", 256, FailureTypes.ValidationFailed, 0 },
    };

    [Fact]
    public async Task SaveAsync_SameBytesTwoTimes_WritesOneFileAndNoTemporaryFile_D605()
    {
        // Arrange
        await Store.SaveAsync(Day1, null, Abc, Ct);

        // Act
        await Store.SaveAsync(Day1, null, Abc, Ct);

        // Assert
        Assert.Equal([$"2030-01-01/no-tenant/{AttachmentStoreTestRows.AbcHash}"], _folder.Files());
    }

    [Theory]
    [MemberData(nameof(TenantNameLengthRows))]
    public async Task SaveAsync_TenantFolderNameAtAndAbove255Characters_GivesValidationFailedOnlyAbove255_D605(
        string row, int length, FailureType? expected, int fileCount)
    {
        // Arrange
        var tenant = new TenantId(new string('a', length)); // the folder name of the tenant has the length of the row

        // Act
        var key = await Store.SaveAsync(Day1, tenant, Abc, Ct);

        // Assert
        Assert.Equal((row, expected, fileCount), (row, key.Failure?.Type, _folder.Files().Count));
    }

    [Fact]
    public async Task SaveAsync_NoRootFolder_GivesUnavailableAndCreatesNoFolder()
    {
        // Arrange
        var rootPath = Path.Combine(_folder.RootPath, "not-mounted"); // the root folder does not exist
        var store = new FileSystemAttachmentStore(rootPath, Time);

        // Act
        var key = await store.SaveAsync(Day1, null, Abc, Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, false), (key.Failure?.Type, Directory.Exists(rootPath)));
    }

    [Fact]
    public async Task PurgeAsync_NoRootFolder_GivesUnavailable()
    {
        // Arrange
        var store = new FileSystemAttachmentStore(StoreFolders.Missing(), Time); // the root folder does not exist

        // Act
        var days = await store.PurgeAsync(Day1, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, days.Failure?.Type);
    }

    [Fact]
    public async Task OpenReadAsync_NoRootFolder_GivesUnavailable_D611()
    {
        // Arrange
        var store = new FileSystemAttachmentStore(Path.Combine(_folder.RootPath, "not-mounted"), Time); // the root folder does not exist

        // Act
        var stream = await store.OpenReadAsync($"2030-01-01/no-tenant/{AttachmentStoreTestRows.AbcHash}", Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, stream.Failure?.Type);
    }

    [Fact]
    public async Task OpenReadAsync_OpenStream_AnotherReadAndADeleteOfTheFileSucceed()
    {
        // Arrange
        var key = (await Store.SaveAsync(Day1, null, Abc, Ct)).Value;
        await using var first = (await Store.OpenReadAsync(key, Ct)).Value;

        // Act
        var second = await Store.OpenReadAsync(key, Ct);
        await using var secondStream = second.Value;
        var deleted = await Store.PurgeAsync(new DateTime(2030, 1, 2, 0, 0, 0, DateTimeKind.Utc), Ct);

        // Assert
        Assert.Equal((true, 1), (second.IsSuccess, deleted.Value.Days));
    }

    [Fact]
    public async Task PurgeAsync_FoldersWithOtherNames_KeepsThemAndTheirFiles_D608()
    {
        // Arrange
        await Store.SaveAsync(Day1, null, Abc, Ct);
        Directory.CreateDirectory(Path.Combine(Store.RootPath, "notes"));
        File.WriteAllText(Path.Combine(Store.RootPath, "notes", "readme.txt"), "kept");
        Directory.CreateDirectory(Path.Combine(Store.RootPath, "2030-1-1"));
        File.WriteAllText(Path.Combine(Store.RootPath, "2030-1-1", "file"), "kept");

        // Act
        var deleted = await Store.PurgeAsync(new DateTime(2030, 2, 1, 0, 0, 0, DateTimeKind.Utc), Ct);

        // Assert
        Assert.Equal((1, "2030-1-1/file,notes/readme.txt"), (deleted.Value.Days, string.Join(",", _folder.Files())));
    }

    [Fact]
    public async Task SaveStaticAsync_NewVersion_HasTheTimeOfTheClockAsItsWriteTime_D615()
    {
        // Arrange
        Time.Advance(TimeSpan.FromHours(5));

        // Act
        var key = await Store.SaveStaticAsync(Terms, Abc, Ct);

        // Assert
        Assert.Equal(new DateTime(2030, 1, 1, 5, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(Path.Combine(_folder.RootPath, key.Value)));
    }

    [Fact]
    public async Task SaveStaticAsync_SecondStoreOnTheSameRoot_ReadsTheVersionsOfTheFirstStore_D615()
    {
        // Arrange
        var other = new FileSystemAttachmentStore(_folder.RootPath, Time);
        await Store.SaveStaticAsync(Terms, Abc, Ct);

        // Act
        var sameContent = await other.SaveStaticAsync(Terms, Abc, Ct);
        var otherContent = await other.SaveStaticAsync(Terms, Def, Ct);
        var newestOfTheOther = await Store.SaveStaticAsync(Terms, Def, Ct);

        // Assert
        Assert.Equal(
            ("static/shared/en.terms.pdf/1", "static/shared/en.terms.pdf/2", "static/shared/en.terms.pdf/2"),
            (sameContent.Value, otherContent.Value, newestOfTheOther.Value));
        Assert.Equal(["static/shared/en.terms.pdf/1", "static/shared/en.terms.pdf/2"], _folder.Files());
    }

    [Fact]
    public async Task SaveStaticAsync_TwoStoresOnTheSameRootInParallel_CreateOneVersionAndLeaveNoTemporaryFile_D615()
    {
        // Arrange
        var other = new FileSystemAttachmentStore(_folder.RootPath, Time);

        // Act
        var keys = await Task.WhenAll(
            Task.Run(async () => (await Store.SaveStaticAsync(Terms, Abc, Ct)).Value, Ct),
            Task.Run(async () => (await other.SaveStaticAsync(Terms, Abc, Ct)).Value, Ct));

        // Assert
        Assert.Equal(["static/shared/en.terms.pdf/1", "static/shared/en.terms.pdf/1"], keys);
        Assert.Equal(["static/shared/en.terms.pdf/1"], _folder.Files());
    }

    [Fact]
    public async Task SaveStaticAsync_FolderWithTheFile03_GivesVersion1AndThePurgeKeepsTheFile_D615()
    {
        // Arrange
        var folder = Directory.CreateDirectory(Path.Combine(_folder.RootPath, "static", "shared", "en.terms.pdf")).FullName;
        File.WriteAllText(Path.Combine(folder, "03"), "no version"); // a 0 in front is no version

        // Act
        var key = await Store.SaveStaticAsync(Terms, Abc, Ct);
        Time.Advance(TimeSpan.FromDays(1));
        await Store.SaveStaticAsync(Terms, Def, Ct);
        var deleted = await Store.PurgeAsync(TestHost.Start.UtcDateTime.AddDays(30), Ct);

        // Assert
        Assert.Equal(
            ("static/shared/en.terms.pdf/1", 1, "static/shared/en.terms.pdf/03,static/shared/en.terms.pdf/2"),
            (key.Value, deleted.Value.StaticVersions, string.Join(",", _folder.Files())));
    }

    [Fact]
    public async Task PurgeAsync_TemporaryFilesAroundTheCutoff_DeletesOnlyTheFileWrittenBeforeTheCutoff_D616()
    {
        // Arrange
        var folder = Directory.CreateDirectory(Path.Combine(_folder.RootPath, "static", "shared", "en.terms.pdf")).FullName;
        var cutoff = TestHost.Start.UtcDateTime;
        WriteFile(Path.Combine(folder, "old.tmp"), cutoff.AddTicks(-1));
        WriteFile(Path.Combine(folder, "new.tmp"), cutoff);

        // Act
        var deleted = await Store.PurgeAsync(cutoff, Ct);

        // Assert
        Assert.Equal((0, "static/shared/en.terms.pdf/new.tmp"), (deleted.Value.StaticVersions, string.Join(",", _folder.Files())));
    }

    [Fact]
    public async Task SaveStaticAsync_NoRootFolder_GivesUnavailableAndCreatesNoFolder()
    {
        // Arrange
        var rootPath = Path.Combine(_folder.RootPath, "not-mounted");
        var store = new FileSystemAttachmentStore(rootPath, Time); // the root folder does not exist

        // Act
        var key = await store.SaveStaticAsync(Terms, Abc, Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, false), (key.Failure?.Type, Directory.Exists(rootPath)));
    }

    private static void WriteFile(string path, DateTime lastWriteUtc)
    {
        File.WriteAllText(path, "temporary");
        File.SetLastWriteTimeUtc(path, lastWriteUtc);
    }
}
