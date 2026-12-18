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
/// gets no files that the process that sends cannot find.
/// </summary>
/// <param name="rootPath">The root folder of the files.</param>
public sealed class FileSystemAttachmentStore(string rootPath) : IAttachmentStore
{
    /// <summary>The root folder of the files.</summary>
    public string RootPath { get; } = rootPath;

    /// <inheritdoc />
    public ValueTask<FailureOr<string>> SaveAsync(DateTime createdAtUtc, TenantId? tenant, ReadOnlyMemory<byte> content, CancellationToken ct) =>
        ValueTask.FromResult(
            !Directory.Exists(RootPath) ? MissingRootError()
            : FileFailures.Run(() => Save(createdAtUtc, tenant, content)));

    /// <inheritdoc />
    public ValueTask<FailureOr<Stream>> OpenReadAsync(string key, CancellationToken ct) =>
        ValueTask.FromResult(
            !AttachmentKeys.IsValid(key) ? AttachmentKeys.KeyError()
            : !Directory.Exists(RootPath) ? MissingRootError()
            : FileFailures.Run(() => Open(key)));

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> PurgeAsync(DateTime cutoffUtc, CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(() => Purge(cutoffUtc)));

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

    private FailureOr<int> Purge(DateTime cutoffUtc)
    {
        if (!Directory.Exists(RootPath))
        {
            return 0;
        }

        var deleted = 0;
        foreach (var folder in Directory.GetDirectories(RootPath))
        {
            if (AttachmentKeys.DayStartOf(Path.GetFileName(folder)) is { } dayStart && AttachmentKeys.EndsAtOrBefore(dayStart, cutoffUtc))
            {
                Directory.Delete(folder, recursive: true);
                deleted++;
            }
        }

        return deleted;
    }

    private string PathOf(string key) => Path.Combine(RootPath, key);

    private static Failure MissingRootError() => new(
        FailureTypes.Unavailable,
        "The root folder of the file attachment store does not exist. Mount the folder, or set RootPath of FileAttachmentStoreOptions to the folder of the files.");
}
