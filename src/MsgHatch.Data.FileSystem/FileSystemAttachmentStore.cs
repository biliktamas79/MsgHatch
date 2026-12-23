using System.Collections.Concurrent;
using System.Security.Cryptography;
using MsgHatch.Domain.Attachments;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// The attachment files on the local file system (section 4.10, D604, D605): each file under
/// <c>{RootPath}/{yyyy-MM-dd}/{tenant folder}/{sha256}</c>. A save writes a temporary file, sends it to the disk, and
/// gives it its name with the exclusive create of the message files (D312), so a reader never sees half a file. A purge
/// deletes each day folder whose day ends at or before the cutoff, and skips each other name. The root holds personal
/// data, and must be the same folder for each process that composes and each process that sends. The store never
/// creates the root: a save and a read on a missing root give <c>Unavailable</c>, so a volume that is not mounted
/// gets no files that the process that sends cannot find. The versions of a static file (D615, D616) are the files
/// <c>static/{store}/{company folder?}/{language}.{name}/{n}</c>, with the time of the clock as their write time.
/// </summary>
/// <param name="rootPath">The root folder of the files.</param>
/// <param name="time">The clock of the write time of a static version.</param>
public sealed class FileSystemAttachmentStore(string rootPath, TimeProvider time) : IAttachmentStore
{
    /// <summary>The starts of one save of a static version: the first, and at most 2 more after a create that another process won.</summary>
    private const int _staticStarts = 3;

    private const string _staticFolder = "static";

    private const string _temporaryExtension = ".tmp";

    /// <summary>
    /// The SHA-256 of each static version file by its path. The store never changes a version file, so an entry goes stale
    /// only when an operator deletes the folder of a source while the process runs. A restart of the process removes it.
    /// </summary>
    private readonly ConcurrentDictionary<string, byte[]> _hashes = new(StringComparer.Ordinal);

    /// <summary>The root folder of the files.</summary>
    public string RootPath { get; } = rootPath;

    /// <inheritdoc />
    public ValueTask<FailureOr<string>> SaveAsync(DateTime createdAtUtc, TenantId? tenant, ReadOnlyMemory<byte> content, CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () => Save(createdAtUtc, tenant, content)));

    /// <inheritdoc />
    public ValueTask<FailureOr<string>> SaveStaticAsync(AttachmentSource source, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        return ValueTask.FromResult(
            AttachmentKeys.StaticFolderOf(source) is { } folder
                ? FileFailures.Run(RootPath, () => SaveStatic(folder, content))
                : AttachmentKeys.SourceError());
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<Stream>> OpenReadAsync(string key, CancellationToken ct) =>
        ValueTask.FromResult(
            !AttachmentKeys.IsValid(key) ? AttachmentKeys.KeyError()
            : FileFailures.Run(RootPath, () => Open(key)));

    /// <inheritdoc />
    public ValueTask<FailureOr<DeletedAttachments>> PurgeAsync(DateTime cutoffUtc, CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () => Purge(cutoffUtc)));

    private FailureOr<string> Save(DateTime createdAtUtc, TenantId? tenant, ReadOnlyMemory<byte> content)
    {
        var key = AttachmentKeys.KeyOf(createdAtUtc, tenant, content.Span);
        var path = PathOf(key);
        if (!File.Exists(path))
        {
            MessageFiles.TryCreate(path, content.Span);
        }

        return key;
    }

    /// <summary>
    /// Gives the key of the newest version when it has the same content, or creates version n+1. A create that finds the file
    /// of another process reads the newest version again.
    /// </summary>
    /// <exception cref="IOException">Other processes created a version of the source at each of the 3 starts.</exception>
    private FailureOr<string> SaveStatic(string folder, ReadOnlyMemory<byte> content)
    {
        var hash = SHA256.HashData(content.Span);
        for (var start = 1; start <= _staticStarts; start++)
        {
            var newest = NewestVersionOf(PathOf(folder));
            if (newest > 0 && HashOf(PathOf(AttachmentKeys.StaticKeyOf(folder, newest))).AsSpan().SequenceEqual(hash))
            {
                return AttachmentKeys.StaticKeyOf(folder, newest);
            }

            var key = AttachmentKeys.StaticKeyOf(folder, newest + 1);
            if (MessageFiles.TryCreate(PathOf(key), content.Span, time.GetUtcNow().UtcDateTime))
            {
                _hashes[PathOf(key)] = hash;
                return key;
            }
        }

        throw new IOException(
            $"The attachment store cannot create a new static version after {_staticStarts} tries, because other processes create versions of the same file at the same time. Save the file again.");
    }

    private static int NewestVersionOf(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder).Select(static path => AttachmentKeys.VersionOf(Path.GetFileName(path)) ?? 0).DefaultIfEmpty(0).Max()
            : 0;

    private byte[] HashOf(string path) =>
        _hashes.GetOrAdd(path, static path =>
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return SHA256.HashData(stream);
        });

    private FailureOr<Stream> Open(string key)
    {
        try
        {
            return new FileStream(PathOf(key), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return AttachmentKeys.NotFoundError(key);
        }
    }

    private FailureOr<DeletedAttachments> Purge(DateTime cutoffUtc)
    {
        var days = 0;
        foreach (var folder in Directory.GetDirectories(RootPath))
        {
            if (AttachmentKeys.DayStartOf(Path.GetFileName(folder)) is { } dayStart && AttachmentKeys.EndsAtOrBefore(dayStart, cutoffUtc))
            {
                Directory.Delete(folder, recursive: true);
                days++;
            }
        }

        return new DeletedAttachments(days, PurgeStatic(cutoffUtc));
    }

    /// <summary>
    /// Deletes in each folder of the static versions each version whose next version has a write time at or before the
    /// cutoff, and each temporary file with a write time before the cutoff. A name that is no version, for example <c>03</c>,
    /// stays.
    /// </summary>
    /// <returns>The number of deleted versions.</returns>
    // ponytail: the last version of a removed source stays; delete its folder by hand, and restart the processes that compose
    private int PurgeStatic(DateTime cutoffUtc)
    {
        var root = PathOf(_staticFolder);
        if (!Directory.Exists(root))
        {
            return 0;
        }

        var deleted = 0;
        foreach (var folder in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories))
        {
            var versions = new List<(int Number, string Path)>();
            foreach (var path in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileName(path);
                if (AttachmentKeys.VersionOf(name) is { } number)
                {
                    versions.Add((number, path));
                }
                else if (name.EndsWith(_temporaryExtension, StringComparison.Ordinal) && File.GetLastWriteTimeUtc(path) < cutoffUtc)
                {
                    File.Delete(path);
                }
            }

            versions.Sort();
            for (var index = 0; index < versions.Count - 1; index++)
            {
                if (File.GetLastWriteTimeUtc(versions[index + 1].Path) <= cutoffUtc)
                {
                    File.Delete(versions[index].Path);
                    _hashes.TryRemove(versions[index].Path, out _);
                    deleted++;
                }
            }
        }

        return deleted;
    }

    private string PathOf(string key) => Path.GetFullPath(Path.Combine(RootPath, key));
}
