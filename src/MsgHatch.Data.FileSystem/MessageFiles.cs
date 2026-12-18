using System.Globalization;
using System.Text;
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

    /// <summary>The starts of one add: the first, and at most 2 more after a take-over of a marker (D519).</summary>
    private const int _addStarts = 3;

    /// <summary>The lock file of the take-overs in the marker folder of a tenant (D535). A marker name is a GUID, with no dot.</summary>
    private const string _takeOverLockName = "takeover.lock";

    /// <summary>
    /// The <see cref="Exception.HResult"/> of the Windows error <c>ERROR_ALREADY_EXISTS</c> (183), which a move with no
    /// overwrite to an existing file gives. A later check of the file can miss it, because a take-over can remove it (D535).
    /// </summary>
    private const int _alreadyExists = unchecked((int)0x800700B7);

    /// <summary>The length of <c>{dueAtUtc:yyyyMMddHHmmssfff}_{sequence:D10}_</c>, the part of a file name before its key.</summary>
    private const int _keyStart = 29;
    private static readonly string[] _dueFolders = [_pending, _claimed];
    private static readonly string[] _statusFolders = [_pending, _claimed, "done", "failed", "cancelled"];

    private readonly Lock _claimLock = new();
    private int _sequence;

    /// <summary>
    /// Adds a message file to the folder of its status, for a new message <c>pending</c>, when its key has no marker yet
    /// (D519). The file goes to a temporary file first. Then <see cref="TryCreate"/> creates the marker with 2 lines: the path
    /// of the temporary file and the path of the message file, relative to <paramref name="folder"/>. A rename gives the file
    /// its name, and the marker gets the length 0, the mark of a stored key. A rename that finds no temporary file means that
    /// another caller finished the add. Each other failure of the rename deletes the marker again, so the next add can store
    /// the message. An add that finds a marker with content finishes that add, or takes the marker over and starts again.
    /// </summary>
    /// <returns>False when the key is already stored.</returns>
    /// <exception cref="IOException">Each of the 3 starts of the add found an id marker that it could not finish.</exception>
    public bool Add(string marker, string folder, DeliveryState delivery, string key, byte[] content)
    {
        var status = StatusFolderOf(delivery.Status);
        FileFailures.ThrowIfANameIsTooLong(marker);
        for (var start = 1; start <= _addStarts; start++)
        {
            var path = Path.Combine(folder, status, NewName(delivery.NextTryAtUtc, key));
            var temporary = WriteTemporary(path, content);
            if (TryCreate(marker, UnfinishedAdd.LinesOf(folder, temporary, path)))
            {
                if (MoveOrForget(temporary, path, marker))
                {
                    EmptyMarker(marker);
                }

                return true;
            }

            File.Delete(temporary);
            if (TryFinishTheAddOf(marker, folder, key))
            {
                return false;
            }
        }

        throw new IOException(
            $"The file store cannot take over the id marker of an unfinished add after {_addStarts} tries. Add the message again.");
    }

    /// <summary>Renames the temporary file of an add. Each failure other than a missing temporary file deletes the marker and the temporary file.</summary>
    /// <returns>False when the temporary file is gone, because another caller finished the add.</returns>
    private static bool MoveOrForget(string temporary, string path, string marker)
    {
        try
        {
            return TryMoveFrom(temporary, path);
        }
        catch
        {
            File.Delete(marker);
            File.Delete(temporary);
            throw;
        }
    }

    /// <summary>
    /// Reads the marker that another add created. An empty marker is a stored key, as each marker of an earlier version. A
    /// marker with content is an add that did not end, so this add finishes it: it finds the message file, or renames the
    /// temporary file of the marker to the message file of the marker. With neither file, it takes the marker over (D519).
    /// </summary>
    /// <returns>True when the key is stored, or false when the add must start again.</returns>
    private static bool TryFinishTheAddOf(string marker, string folder, string key)
    {
        var text = TextOfMarker(marker);
        if (text is null)
        {
            return false;
        }

        if (text.Length == 0)
        {
            return true;
        }

        var add = UnfinishedAdd.Of(folder, text);
        if (IsFinished(add, folder, key) || (add is { } paths && (TryMoveFrom(paths.Temporary, paths.Message) || IsFinished(add, folder, key))))
        {
            EmptyMarker(marker);
            return true;
        }

        TakeOver(marker, text);
        return false;
    }

    private static bool IsFinished(UnfinishedAdd? add, string folder, string key) =>
        (add is { } paths && File.Exists(paths.Message)) || Find(folder, key) is not null;

    // ponytail: a take-over trusts one Find, which can miss a file that another process renames at that time, a lock file for each id if two processes add and claim one id at the same time
    /// <summary>
    /// Removes the marker of an add that cannot finish, but only while it holds the take-over lock of the marker folder, and
    /// only when the marker still has the text that the caller read (D535). A busy lock or a changed marker starts the add again.
    /// </summary>
    private static void TakeOver(string marker, string text)
    {
        using var takeOverLock = TryLock(Path.Combine(Path.GetDirectoryName(marker)!, _takeOverLockName));
        if (takeOverLock is null || TextOfMarker(marker) != text)
        {
            return;
        }

        var stale = $"{marker}.{Guid.NewGuid():N}.stale";
        if (TryMoveFrom(marker, stale))
        {
            File.Delete(stale);
        }
    }

    /// <summary>The text of a marker, or null when it does not exist. The open lets a truncate and a rename of the marker run at the same time.</summary>
    private static string? TextOfMarker(string marker)
    {
        try
        {
            using var stream = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Sets the length of a marker to 0, the mark of a stored key, while a reader or a take-over can hold the marker open.</summary>
    private static void EmptyMarker(string marker) =>
        new FileStream(marker, FileMode.Truncate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete).Dispose();

    /// <summary>
    /// Renames a file with no overwrite. On Windows, a rename goes through a handle of the source, so two callers can both
    /// rename one source (checked fact, D531).
    /// </summary>
    /// <returns>False when the source does not exist, because another caller renamed it.</returns>
    private static bool TryMoveFrom(string source, string target)
    {
        try
        {
            File.Move(source, target, overwrite: false);
            return true;
        }
        catch (IOException) when (!File.Exists(source))
        {
            return false;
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
    /// <param name="path">The path of the file.</param>
    /// <param name="content">The content of the file.</param>
    /// <param name="lastWriteUtc">
    /// The write time of the file, or null for the time of the write. The code sets it on the closed temporary file before
    /// the new name, and the link on Linux and the move on Windows keep it (a checked fact, D615).
    /// </param>
    /// <returns>True when it created the file, or false when the file exists.</returns>
    public static bool TryCreate(string path, ReadOnlySpan<byte> content, DateTime? lastWriteUtc = null)
    {
        var temporary = WriteTemporary(path, content);
        try
        {
            if (lastWriteUtc is { } writeTime)
            {
                File.SetLastWriteTimeUtc(temporary, writeTime);
            }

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
    public static IEnumerable<(string Path, T Message)> ReadEach<T>(IEnumerable<string> paths, Func<byte[], FailureOr<T>> read) =>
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
        catch (IOException exception) when (exception.HResult == _alreadyExists)
        {
            return false;
        }
    }

    private static string WriteTemporary(string path, ReadOnlySpan<byte> content)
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

    /// <summary>The full paths of the temporary file and the message file of an add that did not end, from its marker (D519).</summary>
    private sealed record UnfinishedAdd(string Temporary, string Message)
    {
        /// <summary>The content of a new marker: 2 lines with <c>\n</c> after each, relative to the folder, with <c>/</c> between the parts.</summary>
        public static byte[] LinesOf(string folder, string temporary, string message) =>
            Encoding.UTF8.GetBytes($"{RelativeOf(folder, temporary)}\n{RelativeOf(folder, message)}\n");

        /// <summary>The paths of a marker, or null when its text is not 2 paths inside the folder. So no path of a marker leaves the folder.</summary>
        public static UnfinishedAdd? Of(string folder, string text) =>
            text.Split('\n') is [var temporary, var message, ""]
            && PathInside(folder, temporary) is { } temporaryPath
            && PathInside(folder, message) is { } messagePath
                ? new UnfinishedAdd(temporaryPath, messagePath)
                : null;

        private static string RelativeOf(string folder, string path) =>
            Path.GetRelativePath(folder, path).Replace(Path.DirectorySeparatorChar, '/');

        private static string? PathInside(string folder, string relative)
        {
            if (relative.Contains('\0', StringComparison.Ordinal) || Path.IsPathRooted(relative))
            {
                return null;
            }

            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
            var path = Path.GetFullPath(Path.Combine(root, relative));
            return path.Length > root.Length && path.StartsWith(root, StringComparison.Ordinal) ? path : null;
        }
    }
}
