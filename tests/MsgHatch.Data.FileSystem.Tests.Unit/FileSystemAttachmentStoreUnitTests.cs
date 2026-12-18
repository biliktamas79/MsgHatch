using MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Data.FileSystem.Tests.Unit;

public sealed class FileSystemAttachmentStoreUnitTests : AttachmentStoreTestsBase<FileSystemAttachmentStore>
{
    private readonly AttachmentFolder _folder;

    public FileSystemAttachmentStoreUnitTests()
        : this(new AttachmentFolder())
    {
    }

    private FileSystemAttachmentStoreUnitTests(AttachmentFolder folder)
        : base(new FileSystemAttachmentStore(folder.RootPath), folder)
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
        var store = new FileSystemAttachmentStore(rootPath);

        // Act
        var key = await store.SaveAsync(Day1, null, Abc, Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, false), (key.Failure?.Type, Directory.Exists(rootPath)));
    }

    [Fact]
    public async Task PurgeAsync_NoRootFolder_GivesUnavailable()
    {
        // Arrange
        var store = new FileSystemAttachmentStore(StoreFolders.Missing()); // the root folder does not exist

        // Act
        var days = await store.PurgeAsync(Day1, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, days.Failure?.Type);
    }

    [Fact]
    public async Task OpenReadAsync_NoRootFolder_GivesUnavailable_D611()
    {
        // Arrange
        var store = new FileSystemAttachmentStore(Path.Combine(_folder.RootPath, "not-mounted")); // the root folder does not exist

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
        Assert.Equal((true, 1), (second.IsSuccess, deleted.Value));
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
        Assert.Equal((1, "2030-1-1/file,notes/readme.txt"), (deleted.Value, string.Join(",", _folder.Files())));
    }
}
