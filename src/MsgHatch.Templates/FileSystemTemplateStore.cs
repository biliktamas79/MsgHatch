using System.Collections.Concurrent;
using System.Globalization;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Templates;

/// <summary>
/// The template store of a folder (section 4.10). It reads the file <c>[{Scope}/]{MessageType}.{Language}.{Part}.txt</c>
/// or <c>.html</c> of a lookup (D214), with the scope folder of <see cref="ScopeFolders.FolderOf"/>. A scope with no
/// folder gives a miss. The template id is the full path of the file, and the version is its last write time, in ticks.
/// It caches its sources: on each lookup, it reads only the last write time of the file, and reads the file again only
/// when the time changed. It does not cache a miss, because a missing file has no read to skip. As a writer (D218,
/// D223), it writes a temporary file in the folder of the template, and moves it over the file. A save gives a last
/// write time after the version before the save, so each save gives a new <see cref="TemplateKey"/>.
/// </summary>
public sealed class FileSystemTemplateStore : ITemplateStore, ITemplateWriter
{
    private static readonly DateTime _missingFileTimeUtc = DateTime.FromFileTimeUtc(0);

    private readonly string _rootPath;
    private readonly string _requiredRoot;
    private readonly ConcurrentDictionary<TemplateLookup, TemplateSource> _sources = new();

    // ponytail: one write lock for each store, and two processes on one folder can race between the check and the move; a lock file if two operators write one part at the same time
    private readonly Lock _writeLock = new();

    /// <summary>
    /// Makes the store of a folder. The folder must exist, and the store never creates it, because a missing folder is often
    /// a volume that is not mounted: each operation on a missing folder gives <see cref="FailureTypes.Unavailable"/>.
    /// </summary>
    /// <param name="rootPath">The folder of the template files.</param>
    public FileSystemTemplateStore(string rootPath)
        : this(rootPath, rootPath)
    {
    }

    /// <summary>
    /// Makes the store of a folder below a root folder, for example the folder of a tenant. Only the root folder must exist.
    /// The store creates its folder at its first save, and a missing folder gives a miss.
    /// </summary>
    internal FileSystemTemplateStore(string rootPath, string requiredRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        _rootPath = Path.GetFullPath(rootPath);
        _requiredRoot = Path.GetFullPath(requiredRoot);
    }

    /// <summary>
    /// Gives the last write time of a version in UTC, because a version of this store is the last write time of its file in
    /// ticks, for example <c>2030-01-02 15:04:05 UTC</c> (D267). A number out of the range of a time gives the number.
    /// </summary>
    /// <param name="version">A version of this store.</param>
    /// <returns>The text of the version.</returns>
    public string RenderVersion(long version) =>
        version > 0 && version <= DateTime.MaxValue.Ticks
            ? new DateTime(version, DateTimeKind.Utc).ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)
            : version.ToString(CultureInfo.InvariantCulture);

    /// <inheritdoc/>
    public async ValueTask<FailureOr<TemplateSource?>> FindAsync(TemplateLookup lookup, CancellationToken ct)
    {
        try
        {
            var path = TemplateFiles.PathOf(_rootPath, lookup);
            if (path is null)
            {
                return FailureOr<TemplateSource?>.ForValue(null);
            }

            var writeTicks = WriteTicksOf(path);
            if (writeTicks == 0)
            {
                return MissingRoot() is { } missing ? missing : FailureOr<TemplateSource?>.ForValue(null);
            }

            if (_sources.TryGetValue(lookup, out var cached) && cached.Key.Version == writeTicks)
            {
                return FailureOr<TemplateSource?>.ForValue(cached);
            }

            var source = new TemplateSource(new TemplateKey(path, writeTicks), await File.ReadAllTextAsync(path, ct));
            _sources[lookup] = source;
            return FailureOr<TemplateSource?>.ForValue(source);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Unavailable(exception);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// It reads the file <c>[{Scope}/]Attachments/{language}.{name}</c>, with the language escaped as in a template file
    /// name. The id is the full path of the file, and the version is its last write time, in ticks.
    /// </remarks>
    // ponytail: no byte cache, a cache by TemplateKey when a benchmark shows the need
    public async ValueTask<FailureOr<TemplateFile?>> FindFileAsync(TemplateLookup lookup, CancellationToken ct)
    {
        try
        {
            var path = TemplateFiles.AttachmentPathOf(_rootPath, lookup);
            if (path is null)
            {
                return FailureOr<TemplateFile?>.ForValue(null);
            }

            var writeTicks = WriteTicksOf(path);
            if (writeTicks == 0)
            {
                return MissingRoot() is { } missing ? missing : FailureOr<TemplateFile?>.ForValue(null);
            }

            return new TemplateFile(new TemplateKey(path, writeTicks), await File.ReadAllBytesAsync(path, ct));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Unavailable(exception);
        }
    }

    /// <inheritdoc/>
    public ValueTask<FailureOr<IReadOnlyList<TemplateEntry>>> ListAsync(TemplateQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (MissingRoot() is { } missing)
        {
            return ValueTask.FromResult<FailureOr<IReadOnlyList<TemplateEntry>>>(missing);
        }

        try
        {
            IReadOnlyList<TemplateEntry> entries =
            [
                .. FoldersOf(query.Scope)
                    .SelectMany(static folder => EntriesOf(folder.Path, folder.Scope))
                    .Where(entry => query.Type is not { } type || entry.Lookup.Type == type)
                    .OrderBy(static entry => entry.Lookup.Scope, StringComparer.Ordinal)
                    .ThenBy(static entry => entry.Lookup.Language, StringComparer.Ordinal)
                    .ThenBy(static entry => entry.Lookup.Part, StringComparer.Ordinal)
                    .ThenBy(static entry => entry.Lookup.Kind),
            ];
            return ValueTask.FromResult(FailureOr<IReadOnlyList<TemplateEntry>>.ForValue(entries));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ValueTask.FromResult<FailureOr<IReadOnlyList<TemplateEntry>>>(Unavailable(exception));
        }
    }

    /// <inheritdoc/>
    public ValueTask<FailureOr<TemplateEntry>> SaveAsync(TemplateLookup lookup, string text, long expectedVersion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(text);
        ct.ThrowIfCancellationRequested();
        var path = TemplateFiles.PathOf(_rootPath, lookup);
        if (path is null)
        {
            return ValueTask.FromResult<FailureOr<TemplateEntry>>(new Failure(FailureTypes.ValidationFailed, "The template scope must be null or a company id that is not empty. An empty scope has no folder."));
        }

        if (MissingRoot() is { } missing)
        {
            return ValueTask.FromResult<FailureOr<TemplateEntry>>(missing);
        }

        try
        {
            lock (_writeLock)
            {
                return ValueTask.FromResult(Save(lookup, path, text, expectedVersion));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ValueTask.FromResult<FailureOr<TemplateEntry>>(Unavailable(exception));
        }
    }

    /// <inheritdoc/>
    public ValueTask<Failure?> DeleteAsync(TemplateLookup lookup, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var path = TemplateFiles.PathOf(_rootPath, lookup);
        if (MissingRoot() is { } missing)
        {
            return ValueTask.FromResult<Failure?>(missing);
        }

        try
        {
            lock (_writeLock)
            {
                if (path is not null && File.Exists(path))
                {
                    File.Delete(path);
                }
            }

            return ValueTask.FromResult<Failure?>(null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ValueTask.FromResult<Failure?>(Unavailable(exception));
        }
    }

    private static FailureOr<TemplateEntry> Save(TemplateLookup lookup, string path, string text, long expectedVersion)
    {
        var storedVersion = WriteTicksOf(path);
        if (storedVersion != expectedVersion)
        {
            return new Failure(
                FailureTypes.Conflict,
                $"The stored version of the {lookup.Kind} {lookup.Part} template of {lookup.Type.Name} in the language {lookup.Language} is {storedVersion}, not the expected {expectedVersion}. Read the template again, and save it with its stored version.");
        }

        var folder = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(folder);
        var temporaryPath = Path.Combine(folder, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporaryPath, text);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }

        return new TemplateEntry(lookup, VersionAfter(path, storedVersion));
    }

    private static long VersionAfter(string path, long storedVersion)
    {
        var version = WriteTicksOf(path);
        if (version > storedVersion)
        {
            return version;
        }

        File.SetLastWriteTimeUtc(path, new DateTime(storedVersion + 1, DateTimeKind.Utc));
        return storedVersion + 1;
    }

    private IEnumerable<(string Path, string? Scope)> FoldersOf(string? scope)
    {
        if (!Directory.Exists(_rootPath))
        {
            yield break;
        }

        if (scope is not null)
        {
            if (ScopeFolders.FolderOf(scope) is { } folder && Directory.Exists(Path.Combine(_rootPath, folder)))
            {
                yield return (Path.Combine(_rootPath, folder), scope);
            }

            yield break;
        }

        yield return (_rootPath, null);
        foreach (var directory in Directory.EnumerateDirectories(_rootPath))
        {
            if (ScopeFolders.ScopeOf(Path.GetFileName(directory)) is { } directoryScope)
            {
                yield return (directory, directoryScope);
            }
        }
    }

    private static IEnumerable<TemplateEntry> EntriesOf(string folder, string? scope) =>
        Directory.EnumerateFiles(folder)
            .Select(path => (Path: path, Lookup: TemplateFiles.LookupOf(Path.GetFileName(path), scope)))
            .Where(static file => file.Lookup is not null)
            .Select(static file => new TemplateEntry(file.Lookup!.Value, WriteTicksOf(file.Path)))
            .Where(static entry => entry.Version != 0);

    private static Failure Unavailable(Exception exception) => new(FailureTypes.Unavailable, exception.Message, exception);

    private Failure? MissingRoot() =>
        Directory.Exists(_requiredRoot)
            ? null
            : new Failure(
                FailureTypes.Unavailable,
                "The root folder of the template store must exist, and the store never creates it, because a missing root folder is often a volume that is not mounted. Create the folder, mount the volume, or correct the root folder of the setup.");

    private static long WriteTicksOf(string path)
    {
        var lastWriteUtc = File.GetLastWriteTimeUtc(path);
        return lastWriteUtc == _missingFileTimeUtc ? 0 : lastWriteUtc.Ticks;
    }
}
