using System.Globalization;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// The folder helper of the two file stores (section 4.5, D26). A message folder has the status folders
/// <c>pending</c>, <c>claimed</c>, <c>done</c>, <c>failed</c>, and <c>cancelled</c>. A file name is
/// <c>{dueAtUtc:yyyyMMddHHmmssfff}_{sequence}_{key}.json</c>. The sequence counts the files that one instance adds, and a
/// change of the due time keeps it, so a sort by name keeps the add order of the messages with the same due time (D144,
/// D-12). A marker <c>ids/{tenantFolder}/{id}</c> under the root of a store records each stored key.
/// </summary>
internal sealed class MessageFiles
{
    private const string _pending = "pending";
    private const string _claimed = "claimed";
    private const string _timeFormat = "yyyyMMddHHmmssfff";
    private const string _jsonPattern = "*.json";

    /// <summary>The length of <c>{dueAtUtc:yyyyMMddHHmmssfff}_{sequence:D10}_</c>, the part of a file name before its key.</summary>
    private const int _keyStart = 29;
    private static readonly string[] _dueFolders = [_pending, _claimed];
    private static readonly string[] _statusFolders = [_pending, _claimed, "done", "failed", "cancelled"];

    private readonly Lock _claimLock = new();
    private int _sequence;

    /// <summary>
    /// Adds a message file to the folder of its status, for a new message <c>pending</c>, when its key has no marker
    /// yet. The file goes to a temporary file first. Then the marker is created with <see cref="FileMode.CreateNew"/>,
    /// and a rename gives the file its name. A rename that fails deletes the marker again, so the next add can store
    /// the message.
    /// </summary>
    /// <returns>False when the key is already stored.</returns>
    // ponytail: a crash between the marker and the rename loses the message, use a database store when a crash must not lose one
    public bool Add(string marker, string folder, DeliveryState delivery, string key, byte[] content)
    {
        var path = Path.Combine(folder, StatusFolderOf(delivery.Status), NewName(delivery.NextTryAtUtc, key));
        FileFailures.ThrowIfANameIsTooLong(marker);
        var temporary = WriteTemporary(path, content);
        if (!TryCreateMarker(marker))
        {
            File.Delete(temporary);
            return false;
        }

        MoveOrForget(temporary, path, marker);
        return true;
    }

    private static void MoveOrForget(string temporary, string path, string marker)
    {
        try
        {
            File.Move(temporary, path);
        }
        catch
        {
            File.Delete(marker);
            File.Delete(temporary);
            throw;
        }
    }

    /// <summary>
    /// Moves the due files of the folders to <c>claimed</c>, in the order of their names, with the lease end as their
    /// new due time (D103). A file is due in <c>pending</c> at its due time, and in <c>claimed</c> when its lease ends.
    /// The first caller that moves a file wins, and the others skip that file. The claims of one instance take turns.
    /// </summary>
    /// <returns>The new paths of the claimed files.</returns>
    // ponytail: Windows renames through a handle, so two processes can rarely claim one file in the same lease, use a database store for exact claims
    public IReadOnlyList<string> ClaimDue(IReadOnlyList<string> folders, int maxCount, DateTime nowUtc, DateTime leaseUntilUtc)
    {
        var claimed = new List<string>();
        lock (_claimLock)
        {
            foreach (var file in DueFiles(folders, nowUtc))
            {
                var target = Path.Combine(file.Folder, _claimed, WithDueAt(Path.GetFileName(file.Path), leaseUntilUtc));
                if (TryMove(file.Path, target))
                {
                    claimed.Add(target);
                }

                if (claimed.Count == maxCount)
                {
                    break;
                }
            }
        }

        return claimed;
    }

    /// <summary>
    /// Runs a change of the files of one instance while no claim and no other change of the instance runs, so a retry,
    /// a cancel, a try record, a purge, or the lease write of a claim never moves or deletes a file that another of them
    /// moves at the same time (D-11).
    /// </summary>
    public T WhileNoClaimRuns<T>(Func<T> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_claimLock)
        {
            return change();
        }
    }

    /// <summary>The earliest due time in <c>pending</c> and <c>claimed</c> of the folders, so it includes the lease ends.</summary>
    public static DateTime? NextDueAtUtc(IReadOnlyList<string> folders) =>
        DueFolderFiles(folders).Select(static file => (DateTime?)file.DueAtUtc).Min();

    /// <summary>
    /// Finds the file of a key in the status folders of one folder. The search pattern also finds each file whose key ends
    /// with <c>_{key}</c>, for example the file of a tenant whose name is the id of a message with no tenant, so only a file
    /// with exactly the key after the time and the sequence counts.
    /// </summary>
    public static string? Find(string folder, string key) =>
        _statusFolders.SelectMany(status => FilesOf(Path.Combine(folder, status), $"*_{key}.json")).FirstOrDefault(path => HasKey(path, key));

    private static bool HasKey(string path, string key)
    {
        var name = Path.GetFileName(path.AsSpan());
        return name.Length > _keyStart && name[_keyStart..].Equals($"{key}.json", StringComparison.Ordinal);
    }

    /// <summary>The key part of a file name: the id, and for a tenant also the name of the tenant.</summary>
    public static string KeyOf(Guid id, TenantId? tenant) =>
        tenant is { } value ? $"{id:D}_{FileNames.Escape(value.Value)}" : id.ToString("D");

    /// <summary>The marker <c>ids/{tenantFolder}/{id}</c> of a stored key under the root of a store.</summary>
    public static string MarkerOf(string root, TenantId? tenant, Guid id) =>
        tenant is { } value
            ? Path.Combine(root, "ids", "tenants", FileNames.Escape(value.Value), id.ToString("D"))
            : Path.Combine(root, "ids", "no-tenant", id.ToString("D"));

    /// <summary>
    /// Writes the new content of a file into the folder of its status, with its next try time as the due time, through
    /// a temporary file and a rename. Then it deletes the old file when the path changed, so a reader never sees half a file.
    /// </summary>
    public static void Replace(string path, DeliveryState delivery, byte[] content)
    {
        var target = Path.Combine(
            FolderOf(path), StatusFolderOf(delivery.Status), WithDueAt(Path.GetFileName(path), delivery.NextTryAtUtc));
        File.Move(WriteTemporary(target, content), target, overwrite: true);
        if (!string.Equals(target, path, StringComparison.Ordinal))
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Creates a file with its whole content through a temporary file and a new name that fails when the file exists (D312): a
    /// hard link on Linux and macOS, and a move with no overwrite on Windows. So of two parallel creators of one path only the
    /// first succeeds, and a reader never sees half a file.
    /// </summary>
    /// <returns>True when it created the file, or false when the file exists.</returns>
    public static bool TryCreate(string path, byte[] content)
    {
        var temporary = WriteTemporary(path, content);
        try
        {
            return OperatingSystem.IsWindows() ? TryMoveToNew(temporary, path) : UnixFiles.TryLink(temporary, path);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Writes the new content of a file in its place, through a temporary file and a rename.</summary>
    public static void Overwrite(string path, byte[] content) => File.Move(WriteTemporary(path, content), path, overwrite: true);

    /// <summary>Moves a file into <c>failed</c> unchanged, for example a file that the code cannot read.</summary>
    public static void MoveToFailed(string path)
    {
        var target = Path.Combine(FolderOf(path), StatusFolderOf(DeliveryStatus.Failed), Path.GetFileName(path));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(path, target, overwrite: true);
    }

    /// <summary>The finished statuses, whose files a purge can delete (D128).</summary>
    public static readonly DeliveryStatus[] FinishedStatuses = [DeliveryStatus.Done, DeliveryStatus.Failed, DeliveryStatus.Cancelled];

    /// <summary>The message files of the folders of the given statuses of one folder. The status pending includes <c>claimed</c>.</summary>
    public static IEnumerable<string> FilesOf(string folder, IEnumerable<DeliveryStatus> statuses) =>
        statuses
            .SelectMany(static status => status == DeliveryStatus.Pending ? _dueFolders : [StatusFolderOf(status)])
            .Distinct(StringComparer.Ordinal)
            .SelectMany(status => FilesOf(Path.Combine(folder, status), _jsonPattern));

    /// <summary>
    /// Reads each file with its reader, and skips a file that the code cannot read, for example invalid JSON or a newer
    /// version (D167). It also skips a file that a claim renamed or holds open after the list of the folder (D-9).
    /// </summary>
    // ponytail: a query reads each file, use a database store for a large outbox
    public static IEnumerable<(string Path, T Message)> ReadEach<T>(IEnumerable<string> paths, Func<byte[], ErrorOr<T>> read) =>
        from path in paths
        let content = ContentOrNull(path)
        where content is not null
        let message = read(content)
        where message.IsSuccess
        select (path, message.Value);

    /// <summary>
    /// Opens a lock file with <see cref="FileShare.None"/>, or gives null when another caller holds it. The open file is the
    /// lock: Windows refuses a second open, and Linux and macOS take an exclusive advisory lock. The end of a process
    /// releases the lock, and the empty lock file stays.
    /// </summary>
    public static FileStream? TryLock(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static byte[]? ContentOrNull(string path)
    {
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Deletes the file of a purged message and the marker of its key, so that its id is a new message when it comes again.</summary>
    public static void DeletePurged(string path, string marker)
    {
        File.Delete(path);
        File.Delete(marker);
    }

    /// <summary>Deletes a root folder with its files.</summary>
    /// <returns>The number of message files that it deleted.</returns>
    public static int DeleteRoot(string root)
    {
        if (!Directory.Exists(root))
        {
            return 0;
        }

        var count = Directory.EnumerateFiles(root, _jsonPattern, SearchOption.AllDirectories).Count();
        Directory.Delete(root, recursive: true);
        return count;
    }

    private string NewName(DateTime dueAtUtc, string key)
    {
        var sequence = (uint)Interlocked.Increment(ref _sequence);
        return $"{TimeOf(dueAtUtc)}_{sequence.ToString("D10", CultureInfo.InvariantCulture)}_{key}.json";
    }

    private static IEnumerable<DueFile> DueFiles(IReadOnlyList<string> folders, DateTime nowUtc) =>
        DueFolderFiles(folders)
            .Where(file => file.DueAtUtc <= nowUtc)
            .OrderBy(static file => Path.GetFileName(file.Path), StringComparer.Ordinal);

    private static IEnumerable<DueFile> DueFolderFiles(IReadOnlyList<string> folders) =>
        from folder in folders
        from status in _dueFolders
        from path in FilesOf(Path.Combine(folder, status), _jsonPattern)
        let dueAtUtc = DueAtOf(path)
        where dueAtUtc is not null
        select new DueFile(folder, path, dueAtUtc.Value);

    private static IEnumerable<string> FilesOf(string directory, string pattern) =>
        Directory.Exists(directory) ? Directory.EnumerateFiles(directory, pattern) : [];

    private static bool TryMove(string path, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        try
        {
            File.Move(path, target);
            return true;
        }
        catch (Exception exception) when (IsLostRace(exception, path))
        {
            return false;
        }
    }

    /// <summary>
    /// Windows gives <see cref="UnauthorizedAccessException"/> for a rename that meets a file that another caller
    /// replaces at the same time. With the source gone, another caller claimed the file.
    /// </summary>
    private static bool IsLostRace(Exception exception, string path) =>
        exception is IOException || (exception is UnauthorizedAccessException && !File.Exists(path));

    private static bool TryMoveToNew(string temporary, string path)
    {
        try
        {
            File.Move(temporary, path, overwrite: false);
            return true;
        }
        catch (IOException) when (File.Exists(path))
        {
            return false;
        }
    }

    private static bool TryCreateMarker(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None).Dispose();
            return true;
        }
        catch (IOException) when (File.Exists(path))
        {
            return false;
        }
    }

    private static string WriteTemporary(string path, byte[] content)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $"{Guid.NewGuid():N}.tmp");
        FileFailures.ThrowIfANameIsTooLong(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            stream.Write(content);
            stream.Flush(flushToDisk: true);
        }

        return temporary;
    }

    private static string FolderOf(string path) => Path.GetDirectoryName(Path.GetDirectoryName(path))!;

    private static string StatusFolderOf(DeliveryStatus status) => status switch
    {
        DeliveryStatus.Pending => _pending,
        DeliveryStatus.Done => "done",
        DeliveryStatus.Failed => "failed",
        DeliveryStatus.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(
            nameof(status), status, $"A message file needs a known delivery status. The status {(int)status} has no folder."),
    };

    private static string WithDueAt(string name, DateTime dueAtUtc) => string.Concat(TimeOf(dueAtUtc), name.AsSpan(_timeFormat.Length));

    private static DateTime? DueAtOf(string path)
    {
        var name = Path.GetFileName(path.AsSpan());
        return name.Length >= _timeFormat.Length
            && DateTime.TryParseExact(
                name[.._timeFormat.Length], _timeFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dueAtUtc)
            ? dueAtUtc
            : null;
    }

    private static string TimeOf(DateTime dueAtUtc) =>
        new DateTime(RoundUpToMillisecond(dueAtUtc.Ticks), DateTimeKind.Utc).ToString(_timeFormat, CultureInfo.InvariantCulture);

    private static long RoundUpToMillisecond(long ticks) =>
        (ticks + TimeSpan.TicksPerMillisecond - 1) / TimeSpan.TicksPerMillisecond * TimeSpan.TicksPerMillisecond;

    private readonly record struct DueFile(string Folder, string Path, DateTime DueAtUtc);
}
