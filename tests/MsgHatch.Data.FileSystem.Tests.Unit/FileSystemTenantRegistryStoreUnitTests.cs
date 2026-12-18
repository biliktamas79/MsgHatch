using System.Text.Json;
using System.Text.RegularExpressions;
using MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Data.FileSystem.Tests.Unit;

public sealed class FileSystemTenantRegistryStoreUnitTests()
    : TenantRegistryStoreTestsBase<FileSystemTenantRegistryStore>(
        new FileSystemTenantRegistryStore(StoreFolders.New()),
        static store => new FileSystemTenantRegistryStoreTestData(store))
{
    [Fact]
    public async Task SaveTenantAsync_NoRootFolder_GivesUnavailableAndCreatesNoFolder()
    {
        // Arrange
        var rootPath = StoreFolders.Missing(); // the root folder does not exist
        var store = new FileSystemTenantRegistryStore(rootPath);

        // Act
        var error = await store.SaveTenantAsync(ATenantEntry(new TenantId("north")), Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, false), (error?.Type, Directory.Exists(rootPath)));
    }

    [Fact]
    public async Task GetTenantsAsync_NoRootFolder_GivesUnavailable()
    {
        // Arrange
        var store = new FileSystemTenantRegistryStore(StoreFolders.Missing()); // the root folder does not exist

        // Act
        var tenants = await store.GetTenantsAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, tenants.Failure?.Type);
    }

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

    [Fact]
    public async Task Serialize_TenantEntryOfTheGoldenSample_GivesTheSameJson()
    {
        // Arrange
        var entry = ATenantEntry(North, displayName: "North shops", description: "The shops of the north");

        // Act
        await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal(
            """{"schemaVersion":1,"tenant":"north","displayName":"North shops","description":"The shops of the north","revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}""",
            await File.ReadAllTextAsync(TenantFile("north.json"), Ct));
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
        Assert.Equal((FailureTypes.ValidationFailed, false), (error?.Type, Directory.Exists(Path.Combine(Store.RootPath, "registry", "tenants"))));
    }

    [Fact]
    public async Task SaveTenantAsync_TenantWhoseFileNameHasMoreThan255Characters_GivesTheRuleTheTypeNameAndTheHResultAsTheMessage_D496()
    {
        // Arrange
        var entry = ATenantEntry(new TenantId(new string('A', 125) + "b")); // the file name has 256 characters

        // Act
        var error = await Store.SaveTenantAsync(entry, Ct);

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, error?.Type);
        Assert.IsType<PathTooLongException>(error?.Exception);
        Assert.Matches(
            @"^A file or folder name of the file store must have at most 255 characters, the limit of NTFS, ext4, and APFS, and the operating system also has a limit for the whole path\. Use a shorter id or a shorter root folder \(D385\)\. PathTooLongException \(0x[0-9A-F]{8}\)$",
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
        var exception = Assert.IsType<InvalidDataException>(entry.Failure?.Exception);
        Assert.Equal(exception.Message, entry.Failure?.Message);
    }

    [Fact]
    public async Task GetTenantAsync_FileOfANewerSchemaVersion_NamesThePathInsideTheStoreWithNoRootFolder_D499()
    {
        // Arrange
        await WriteTenantFileAsync("north.json", """{"schemaVersion":2,"tenant":"north","revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}"""); // the version 2 is newer than the code

        // Act
        var entry = await Store.GetTenantAsync(North, Ct);

        // Assert
        var message = Assert.IsType<string>(entry.Failure?.Message);
        Assert.Contains("registry/tenants/north.json", message, StringComparison.Ordinal);
        Assert.DoesNotContain(Store.RootPath, message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetTenantAsync_FileThatIsNotJsonWithAMarker_GivesTheSentenceWithThePathInsideTheStoreAndThePosition_D499()
    {
        // Arrange
        await WriteTenantFileAsync("north.json", "nmarker-7f3a"); // the file holds no JSON literal

        // Act
        var entry = await Store.GetTenantAsync(North, Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, entry.Failure?.Type);
        Assert.Matches(SentenceOf("registry/tenants/north.json", "JsonReaderException"), entry.Failure?.Message);
    }

    [Fact]
    public async Task GetTenantAsync_FileWithAValueOfAWrongJsonType_GivesTheSentenceWithOnlyTheTypeName_D529()
    {
        // Arrange
        await WriteTenantFileAsync(
            "north.json",
            """{"schemaVersion":1,"tenant":"north","revision":"marker-7f3a","lastModifiedAtUtc":"2030-01-01T00:00:00Z"}"""); // the revision is a text, so the read of the parsed object fails at a position in that object

        // Act
        var entry = await Store.GetTenantAsync(North, Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, entry.Failure?.Type);
        Assert.Matches(@"^The file store cannot read the JSON of the file registry/tenants/north\.json\. .*\. JsonException$", entry.Failure?.Message);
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
        Assert.Equal(FailureTypes.UnsupportedVersion, entry.Failure?.Type);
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
        Assert.Equal(FailureTypes.SerializationFailed, tenants.Failure?.Type);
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
        Assert.Equal((FailureTypes.Unavailable, stored), (error?.Type, await StoredAsync(North)));
    }

    /// <summary>The whole message of a file with invalid JSON (D498, D499): the path inside the store, the fix, and the type and the position.</summary>
    private static string SentenceOf(string file, string exceptionType) =>
        $@"^The file store cannot read the JSON of the file {Regex.Escape(file)}\. Correct the file, or move it out of the folder of the store\. {exceptionType} \(line 0, byte \d+\)$";

    private string TenantFile(string name) => Path.Combine(Store.RootPath, "registry", "tenants", name);

    private async Task WriteTenantFileAsync(string name, string content)
    {
        Directory.CreateDirectory(Path.Combine(Store.RootPath, "registry", "tenants"));
        await File.WriteAllTextAsync(TenantFile(name), content, Ct);
    }
}
