using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// The registry settings in JSON files (section 4.20): one file for each entry, <c>{RootPath}/registry/channels/{channel}.json</c>
/// and <c>{RootPath}/registry/message-types/{type}.json</c>. A new entry is a file that the store creates only when no
/// file exists. A change and a delete hold the lock file <c>{RootPath}/registry/write.lock</c>, so of two writers only one
/// changes the entry. Each write goes through a temporary file and a rename, so a crash never leaves half an entry (D-5).
/// </summary>
public sealed class FileSystemRegistrySettingsStore : IRegistrySettingsStore
{
    private readonly string _channels;
    private readonly string _messageTypes;
    private readonly string _writeLock;

    /// <summary>Makes the store on a folder.</summary>
    /// <param name="rootPath">The root folder of the file stores. The entries are under <c>{rootPath}/registry</c>.</param>
    public FileSystemRegistrySettingsStore(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        RootPath = rootPath;
        _channels = Path.Combine(rootPath, "registry", "channels");
        _messageTypes = Path.Combine(rootPath, "registry", "message-types");
        _writeLock = Path.Combine(rootPath, "registry", "write.lock");
    }

    /// <summary>The root folder of the file stores.</summary>
    public string RootPath { get; }

    /// <inheritdoc />
    public ValueTask<FailureOr<RegistryEntries>> GetEntriesAsync(CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () => FailureOr<RegistryEntries>.ForValue(new RegistryEntries(
            [.. ReadAll(_channels, FileStoreJsonContext.Default.ChannelEntry).OrderBy(static entry => entry.Channel.Name, StringComparer.Ordinal)],
            [.. ReadAll(_messageTypes, FileStoreJsonContext.Default.MessageTypeEntry).OrderBy(static entry => entry.Type.Name, StringComparer.Ordinal)]))));

    /// <inheritdoc />
    public ValueTask<Failure?> SaveChannelEntryAsync(ChannelEntry entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ValueTask.FromResult(FileFailures.Run(RootPath, () => Save(
            PathOf(_channels, entry.Channel.Name), entry, entry.Revision, FileStoreJsonContext.Default.ChannelEntry, static stored => stored.Revision)));
    }

    /// <inheritdoc />
    public ValueTask<Failure?> SaveMessageTypeEntryAsync(MessageTypeEntry entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ValueTask.FromResult(FileFailures.Run(RootPath, () => Save(
            PathOf(_messageTypes, entry.Type.Name), entry, entry.Revision, FileStoreJsonContext.Default.MessageTypeEntry,
            static stored => stored.Revision)));
    }

    /// <inheritdoc />
    public ValueTask<Failure?> DeleteChannelEntryAsync(ChannelId channel, CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () => Delete(PathOf(_channels, channel.Name))));

    /// <inheritdoc />
    public ValueTask<Failure?> DeleteMessageTypeEntryAsync(MessageType type, CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () => Delete(PathOf(_messageTypes, type.Name))));

    private static string PathOf(string folder, string name)
    {
        var path = Path.Combine(folder, $"{FileNames.Escape(name)}.json");
        FileFailures.ThrowIfANameIsTooLong(path);
        return path;
    }

    private IEnumerable<T> ReadAll<T>(string folder, JsonTypeInfo<T> json) =>
        Directory.Exists(folder)
            ? [.. Directory.EnumerateFiles(folder, "*.json").Select(path => ReadFile(path, json))]
            : [];

    private T ReadFile<T>(string path, JsonTypeInfo<T> json)
    {
        using var stream = File.OpenRead(path);
        return VersionedFile.Read(stream, json, RootPath, path);
    }

    private Failure? Save<T>(string path, T entry, int revision, JsonTypeInfo<T> json, Func<T, int> revisionOf) =>
        revision == 1 ? Create(path, entry, json) : Replace(path, entry, revision, json, revisionOf);

    private static Failure? Create<T>(string path, T entry, JsonTypeInfo<T> json) =>
        MessageFiles.TryCreate(path, VersionedFile.Write(entry, json)) ? null : Conflict(revision: 1);

    private Failure? Replace<T>(string path, T entry, int revision, JsonTypeInfo<T> json, Func<T, int> revisionOf)
    {
        using var writeLock = LockOrThrow();
        if (!File.Exists(path))
        {
            return Conflict(revision);
        }

        if (revisionOf(ReadFile(path, json)) != revision - 1)
        {
            return Conflict(revision);
        }

        MessageFiles.Overwrite(path, VersionedFile.Write(entry, json));
        return null;
    }

    private Failure? Delete(string path)
    {
        using var writeLock = LockOrThrow();
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return null;
    }

    /// <summary>Takes the write lock of the registry, or throws <see cref="IOException"/>, which gives <see cref="FailureTypes.Unavailable"/>.</summary>
    private FileStream LockOrThrow() =>
        MessageFiles.TryLock(_writeLock) ?? throw new IOException("Another writer of the registry holds its write lock. Save the entry again.");

    private static Failure Conflict(int revision) =>
        new(FailureTypes.Conflict, $"The save of the revision {revision} needs the stored revision {revision - 1}, and another writer saved or deleted the entry first. Read the entry again, and save the change on its stored revision.");
}
