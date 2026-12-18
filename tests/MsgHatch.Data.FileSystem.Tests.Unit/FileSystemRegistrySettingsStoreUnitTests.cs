using System.Text.RegularExpressions;
using MsgHatch.Data.FileSystem.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Tests.Unit.Contracts;

namespace MsgHatch.Data.FileSystem.Tests.Unit;

public sealed class FileSystemRegistrySettingsStoreUnitTests()
    : RegistrySettingsStoreTestsBase<FileSystemRegistrySettingsStore>(
        new FileSystemRegistrySettingsStore(StoreFolders.New()),
        static store => new FileSystemRegistrySettingsStoreTestData(store))
{
    public static TheoryData<string, string> ChannelOfAFileNameOf255CharactersRows => new()
    {
        { "125 capital letters", new string('A', 125) },
        { "124 capital letters and 2 small letters", new string('A', 124) + "aa" },
    };

    public static TheoryData<string, string> ChannelOfAFileNameAbove255CharactersRows => new()
    {
        { "125 capital letters and a small letter", new string('A', 125) + "a" },
        { "127 capital letters", new string('A', 127) },
    };

    [Fact]
    public async Task SaveChannelEntryAsync_NoRootFolder_GivesUnavailableAndCreatesNoFolder()
    {
        // Arrange
        var rootPath = StoreFolders.Missing(); // the root folder does not exist
        var store = new FileSystemRegistrySettingsStore(rootPath);

        // Act
        var error = await store.SaveChannelEntryAsync(AChannelEntry(new ChannelId("email")), Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, false), (error?.Type, Directory.Exists(rootPath)));
    }

    [Fact]
    public async Task GetEntriesAsync_NoRootFolder_GivesUnavailable()
    {
        // Arrange
        var store = new FileSystemRegistrySettingsStore(StoreFolders.Missing()); // the root folder does not exist

        // Act
        var entries = await store.GetEntriesAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, entries.Failure?.Type);
    }

    [Theory]
    [MemberData(nameof(ChannelOfAFileNameOf255CharactersRows))]
    public async Task SaveChannelEntryAsync_ChannelWhoseFileNameHas255Characters_SavesTheEntry_D385(string row, string channel)
    {
        // Arrange
        var entry = AChannelEntry(new ChannelId(channel));

        // Act
        var error = await Store.SaveChannelEntryAsync(entry, Ct);

        // Assert
        Assert.Equal((row, (FailureType?)null, entry), (row, error?.Type, Assert.Single((await Store.GetEntriesAsync(Ct)).Value.Channels)));
    }

    [Theory]
    [MemberData(nameof(ChannelOfAFileNameAbove255CharactersRows))]
    public async Task SaveChannelEntryAsync_ChannelWhoseFileNameHasMoreThan255Characters_GivesValidationFailedAndWritesNoFile_D385(string row, string channel)
    {
        // Arrange
        var entry = AChannelEntry(new ChannelId(channel)); // the file name has more than 255 characters

        // Act
        var error = await Store.SaveChannelEntryAsync(entry, Ct);

        // Assert
        Assert.Equal((row, (FailureType?)FailureTypes.ValidationFailed, 0), (row, error?.Type, FilesUnder(Store.RootPath)));
    }

    [Fact]
    public async Task SaveChannelEntryAsync_ChannelsThatDifferOnlyInCase_KeepsBothEntries_D385()
    {
        // Arrange
        var upper = AChannelEntry(new ChannelId("Test"));
        var lower = AChannelEntry(new ChannelId("test"));

        // Act
        await Store.SaveChannelEntryAsync(upper, Ct);
        await Store.SaveChannelEntryAsync(lower, Ct);

        // Assert
        Assert.Equal([upper, lower], (await Store.GetEntriesAsync(Ct)).Value.Channels);
    }

    [Fact]
    public async Task SaveChannelEntryAsync_NewEntry_WritesTheFileOfTheChannelWithCamelCaseNames()
    {
        // Arrange
        const string displayName = "Shop email";
        var entry = AChannelEntry(Email, displayName: displayName, description: null, enabled: false);

        // Act
        await Store.SaveChannelEntryAsync(entry, Ct);

        // Assert
        Assert.Equal(
            $$"""{"schemaVersion":1,"channel":"{{Email.Name}}","displayName":"{{displayName}}","description":null,"enabled":false,"revision":{{entry.Revision}},"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}""",
            await File.ReadAllTextAsync(Path.Combine(Store.RootPath, "registry", "channels", "^email.json"), Ct));
    }

    [Fact]
    public async Task SaveMessageTypeEntryAsync_NewEntry_WritesTheFileOfTheMessageTypeWithTheChannelNames()
    {
        // Arrange
        var entry = AMessageTypeEntry(TypeA, disabledChannels: [SignalR, Email], displayName: null);

        // Act
        await Store.SaveMessageTypeEntryAsync(entry, Ct);

        // Assert
        Assert.Equal(
            """{"schemaVersion":1,"type":"A","displayName":null,"description":null,"enabled":true,"disabledChannels":["SignalR","Email"],"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}""",
            await File.ReadAllTextAsync(Path.Combine(Store.RootPath, "registry", "message-types", "^a.json"), Ct));
    }

    public static TheoryData<string, string> UnreadableFileRows => new()
    {
        { "channels", "{ not json" },
        { "channels", "null" },
        { "message-types", """{"type":"not a name!","enabled":true,"disabledChannels":[],"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}""" },
        { "message-types", "null" },
        { "message-types", """{"type":"A","enabled":true,"disabledChannels":["not a name!"],"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}""" },
    };

    [Theory]
    [MemberData(nameof(UnreadableFileRows))]
    public async Task GetEntriesAsync_FileThatTheCodeCannotRead_GivesSerializationFailed(string folder, string content)
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(Store.RootPath, "registry", folder));
        await File.WriteAllTextAsync(Path.Combine(Store.RootPath, "registry", folder, "X.json"), content, Ct);

        // Act
        var entries = await Store.GetEntriesAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, entries.Failure?.Type);
    }

    [Fact]
    public async Task GetEntriesAsync_ChannelFileThatIsNotJson_GivesTheSentenceWithThePathInsideTheStoreAndThePosition_D499()
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(Store.RootPath, "registry", "channels"));
        await File.WriteAllTextAsync(Path.Combine(Store.RootPath, "registry", "channels", "X.json"), "nmarker-7f3a", Ct); // the file holds no JSON literal

        // Act
        var entries = await Store.GetEntriesAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, entries.Failure?.Type);
        Assert.Matches(SentenceOf("registry/channels/X.json", "JsonReaderException"), entries.Failure?.Message);
    }

    /// <summary>The whole message of a file with invalid JSON (D498, D499): the path inside the store, the fix, and the type and the position.</summary>
    private static string SentenceOf(string file, string exceptionType) =>
        $@"^The file store cannot read the JSON of the file {Regex.Escape(file)}\. Correct the file, or move it out of the folder of the store\. {exceptionType} \(line 0, byte \d+\)$";

    [Theory]
    [InlineData("channels", """{"schemaVersion":2,"channel":"X","enabled":true,"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}""")]
    [InlineData("message-types", """{"schemaVersion":2,"type":"X","enabled":true,"disabledChannels":[],"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}""")]
    public async Task GetEntriesAsync_FileOfANewerSchemaVersion_GivesUnsupportedVersion_D376(string folder, string content)
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(Store.RootPath, "registry", folder));
        await File.WriteAllTextAsync(Path.Combine(Store.RootPath, "registry", folder, "X.json"), content, Ct); // the version 2 is newer than the code

        // Act
        var entries = await Store.GetEntriesAsync(Ct);

        // Assert
        Assert.Equal(FailureTypes.UnsupportedVersion, entries.Failure?.Type);
    }

    [Fact]
    public async Task GetEntriesAsync_FileWithNoSchemaVersion_GivesTheEntry_D376()
    {
        // Arrange
        var entry = AChannelEntry(Email, displayName: null);
        Directory.CreateDirectory(Path.Combine(Store.RootPath, "registry", "channels"));
        await File.WriteAllTextAsync(
            Path.Combine(Store.RootPath, "registry", "channels", "^email.json"),
            $$"""{"channel":"{{Email.Name}}","displayName":null,"description":null,"enabled":true,"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}""", Ct);

        // Act
        var entries = await Store.GetEntriesAsync(Ct);

        // Assert
        Assert.Equal([entry], entries.Value.Channels);
    }

    [Fact]
    public async Task SaveChannelEntryAsync_UpdateOfAFileOfANewerSchemaVersion_GivesUnsupportedVersionAndKeepsTheFile_D376()
    {
        // Arrange
        const string newer = """{"schemaVersion":2,"channel":"Email","enabled":true,"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}""";
        var path = Path.Combine(Store.RootPath, "registry", "channels", "^email.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, newer, Ct);

        // Act
        var error = await Store.SaveChannelEntryAsync(AChannelEntry(Email, revision: 2), Ct);

        // Assert
        Assert.Equal((FailureTypes.UnsupportedVersion, newer), (error?.Type, await File.ReadAllTextAsync(path, Ct)));
    }

    [Fact]
    public async Task SaveChannelEntryAsync_UpdateOfAFileWithTheJsonNull_GivesSerializationFailed()
    {
        // Arrange
        Directory.CreateDirectory(Path.Combine(Store.RootPath, "registry", "channels"));
        await File.WriteAllTextAsync(Path.Combine(Store.RootPath, "registry", "channels", "^email.json"), "null", Ct);

        // Act
        var error = await Store.SaveChannelEntryAsync(AChannelEntry(Email, revision: 2), Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, error?.Type);
    }

    [Fact]
    public async Task SaveChannelEntryAsync_UpdateWhileAnotherWriterHoldsTheWriteLock_GivesUnavailableAndKeepsTheEntry_D385()
    {
        // Arrange
        var stored = AChannelEntry(Email, revision: 1);
        await Store.SaveChannelEntryAsync(stored, Ct);
        await using var writeLock = new FileStream(
            Path.Combine(Store.RootPath, "registry", "write.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        // Act
        var error = await Store.SaveChannelEntryAsync(AChannelEntry(Email, revision: 2, displayName: "New"), Ct);

        // Assert
        Assert.Equal((FailureTypes.Unavailable, stored), (error?.Type, Assert.Single((await Store.GetEntriesAsync(Ct)).Value.Channels)));
    }

    [Fact]
    public async Task SaveChannelEntryAsync_FileThatAnotherWriterHolds_GivesTheFixedSentenceTheTypeNameAndTheHResultAsTheMessage_D490()
    {
        // Arrange
        await Store.SaveChannelEntryAsync(AChannelEntry(Email, revision: 1), Ct);
        await using var held = new FileStream(
            Path.Combine(Store.RootPath, "registry", "channels", "^email.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        // Act
        var error = await Store.SaveChannelEntryAsync(AChannelEntry(Email, revision: 2, displayName: "New"), Ct);

        // Assert
        Assert.IsType<IOException>(error?.Exception);
        Assert.Matches(@"^A file operation of the file store failed\. IOException \(0x[0-9A-F]{8}\)$", error?.Message);
    }

    [Fact]
    public async Task SaveChannelEntryAsync_FileThatAnotherWriterHolds_GivesUnavailable()
    {
        // Arrange
        await Store.SaveChannelEntryAsync(AChannelEntry(Email, revision: 1), Ct);
        await using var held = new FileStream(
            Path.Combine(Store.RootPath, "registry", "channels", "^email.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        // Act
        var error = await Store.SaveChannelEntryAsync(AChannelEntry(Email, revision: 2), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task SaveChannelEntryAsync_RegistryFolderThatIsAFile_GivesUnavailable()
    {
        // Arrange
        StoreFolders.BlockWithAFile(Path.Combine(Store.RootPath, "registry"));

        // Act
        var error = await Store.SaveChannelEntryAsync(AChannelEntry(Email, revision: 1), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    private static int FilesUnder(string rootPath) =>
        Directory.Exists(rootPath) ? Directory.GetFiles(rootPath, "*", SearchOption.AllDirectories).Length : 0;
}
