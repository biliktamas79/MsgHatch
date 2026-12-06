using System.Text.Json;
using System.Text.RegularExpressions;
using MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Tests.Unit.Contracts;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Data.FileSystem.Tests.Unit;

public sealed class FileSystemTenantRegistryStoreUnitTests()
    : TenantRegistryStoreTestsBase<FileSystemTenantRegistryStore>(
        new FileSystemTenantRegistryStore(StoreFolders.New()),
        static store => new FileSystemTenantRegistryStoreTestData(store))
{
    [Fact]
    public async Task SaveTenantAsync_NewEntry_WritesTheEscapedFileOfTheTenantWithTheSchemaVersion_D391()
    {
        // Arrange
        var entry = ATenantEntry(new TenantId("North.com"), displayName: "North shops");

        // Act
        await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal(
            """{"schemaVersion":1,"tenant":"North.com","displayName":"North shops","description":null,"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}""",
            await File.ReadAllTextAsync(TenantFile("^north%2Ecom.json"), Ct));
    }

    [Theory]
    [MemberData(nameof(DeviceNameRows.EscapedNames), MemberType = typeof(DeviceNameRows))]
    public async Task SaveTenantAsync_TenantIdOfAWindowsDeviceName_WritesTheFileOfTheEscapedName_D493(string tenant, string expectedName)
    {
        // Arrange
        var entry = ATenantEntry(new TenantId(tenant));

        // Act
        await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal(
            (tenant, $"{expectedName}.json"),
            (tenant, string.Join(',', Directory.EnumerateFiles(Path.Combine(Store.RootPath, "registry", "tenants"), "*.json").Select(Path.GetFileName))));
    }

    [Fact]
    public async Task SaveTenantAsync_TenantNul_SavesTheEntryAndReadsItAgain_D481()
    {
        // Arrange
        var nul = new TenantId("nul");
        var entry = ATenantEntry(nul, displayName: "Null device");

        // Act
        await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal("Null device", (await Store.GetTenantAsync(nul, Ct)).Value?.DisplayName);
    }

    [Fact]
    public async Task SaveTenantAsync_TenantWhoseFileNameHasMoreThan255Characters_GivesValidationFailedAndWritesNoFile_D385()
    {
        // Arrange
        var entry = ATenantEntry(new TenantId(new string('A', 126))); // the file name has 257 characters

        // Act
        var error = await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal((Errors.ValidationFailed, false), (error?.Type, Directory.Exists(Path.Combine(Store.RootPath, "registry", "tenants"))));
    }

    [Fact]
    public async Task SaveTenantAsync_TenantWhoseFileNameHasMoreThan255Characters_GivesTheRuleTheTypeNameAndTheHResultAsTheMessage_D496()
    {
        // Arrange
        var entry = ATenantEntry(new TenantId(new string('A', 126))); // the file name has 257 characters

        // Act
        var error = await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.IsType<PathTooLongException>(error?.Exception);
        Assert.Matches(
            @"^A file or folder name of the file store must have at most 255 characters, the limit of NTFS, ext4, and APFS\. The name comes from an id, so use a shorter id \(D385\)\. PathTooLongException \(0x[0-9A-F]{8}\)$",
            error?.Message);
    }

    [Fact]
    public async Task GetTenantAsync_FileOfANewerSchemaVersion_KeepsTheTextOfTheInvalidDataException_D490()
    {
        // Arrange
        await WriteTenantFileAsync("north.json", """{"schemaVersion":2,"tenant":"north","revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}"""); // the version 2 is newer than the code

        // Act
        var entry = await Store.GetTenantAsync(North, Ct);

        // Assert
        var exception = Assert.IsType<InvalidDataException>(entry.Error?.Exception);
        Assert.Equal(exception.Message, entry.Error?.Message);
    }

    [Fact]
    public async Task GetTenantAsync_FileOfANewerSchemaVersion_NamesTheFileWithNoFolderPath_D490()
    {
        // Arrange
        await WriteTenantFileAsync("north.json", """{"schemaVersion":2,"tenant":"north","revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}"""); // the version 2 is newer than the code

        // Act
        var entry = await Store.GetTenantAsync(North, Ct);

        // Assert
        var message = Assert.IsType<string>(entry.Error?.Message);
        Assert.Equal(
            (true, false),
            (message.Contains("north.json", StringComparison.Ordinal), message.Contains(Store.RootPath, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task GetTenantAsync_FileThatIsNotJsonWithAMarker_GivesTheTypeAndThePositionAndNoMarker_D498()
    {
        // Arrange
        await WriteTenantFileAsync("north.json", "nmarker-7f3a"); // the file holds no JSON literal

        // Act
        var entry = await Store.GetTenantAsync(North, Ct);

        // Assert
        var message = Assert.IsType<string>(entry.Error?.Message);
        Assert.Equal(
            (Errors.SerializationFailed, true, false),
            (entry.Error?.Type, Regex.IsMatch(message, @"^JsonException \(line 0, byte \d+\)$"), message.Contains("marker-7f3a", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task DeleteTenantAsync_WriteLockPathThatIsAFolder_GivesTheFixedSentenceTheTypeNameAndTheHResultAsTheMessage_D490()
    {
        // Arrange
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The test needs the UnauthorizedAccessException of Windows for a lock path that is a folder.");
        Directory.CreateDirectory(TenantFile("write.lock")); // a folder in place of the lock file refuses the access

        // Act
        var error = await Store.DeleteTenantAsync(North, Ct);

        // Assert
        Assert.IsType<UnauthorizedAccessException>(error?.Exception);
        Assert.Matches(
            @"^The user of the process must have read and write access to the folder of the file store\. UnauthorizedAccessException \(0x[0-9A-F]{8}\)$",
            error?.Message);
    }

    [Fact]
    public async Task GetTenantAsync_FileOfANewerSchemaVersion_GivesUnsupportedVersion_D376()
    {
        // Arrange
        await WriteTenantFileAsync("north.json", """{"schemaVersion":2,"tenant":"north","revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}"""); // the version 2 is newer than the code

        // Act
        var entry = await Store.GetTenantAsync(North, Ct);

        // Assert
        Assert.Equal(Errors.UnsupportedVersion, entry.Error?.Type);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("""{"schemaVersion":1,"tenant":"","revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}""")]
    public async Task GetTenantsAsync_FileThatTheCodeCannotRead_GivesSerializationFailed(string content)
    {
        // Arrange
        await WriteTenantFileAsync("x.json", content);

        // Act
        var tenants = await Store.GetTenantsAsync(Ct);

        // Assert
        Assert.Equal(Errors.SerializationFailed, tenants.Error?.Type);
    }

    [Fact]
    public async Task SaveTenantAsync_UpdateWhileAnotherWriterHoldsTheWriteLock_GivesUnavailableAndKeepsTheEntry()
    {
        // Arrange
        var stored = ATenantEntry(revision: 1);
        await Store.SaveTenantAsync(stored, Ct);
        await using var writeLock = new FileStream(TenantFile("write.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        // Act
        var error = await Store.SaveTenantAsync(ATenantEntry(revision: 2, displayName: "New"), Ct);

        // Assert
        Assert.Equal((Errors.Unavailable, stored), (error?.Type, await StoredAsync(North)));
    }

    private string TenantFile(string name) => Path.Combine(Store.RootPath, "registry", "tenants", name);

    private async Task WriteTenantFileAsync(string name, string content)
    {
        Directory.CreateDirectory(Path.Combine(Store.RootPath, "registry", "tenants"));
        await File.WriteAllTextAsync(TenantFile(name), content, Ct);
    }
}
