using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// The tenant registry in JSON files (D391, section 4.26): one file for each tenant,
/// <c>{RootPath}/registry/tenants/{escaped id}.json</c>, with the first property <c>schemaVersion</c> (D376). The name of a
/// file is the id escaped as in the other files of the store, so two ids that differ only in case are two files (D359). A new
/// entry is a file that the store creates only when no file exists. A change and a delete hold the lock file
/// <c>{RootPath}/registry/tenants/write.lock</c>, so of two writers only one changes the entry. Each write goes through a
/// temporary file and a rename, so a crash never leaves half an entry (D-5).
/// </summary>
public sealed class FileSystemTenantRegistryStore : ITenantRegistryStore
{
    private readonly string _tenants;
    private readonly string _writeLock;

    /// <summary>Makes the store on a folder.</summary>
    /// <param name="rootPath">The root folder of the file stores. The entries are under <c>{rootPath}/registry/tenants</c>.</param>
    public FileSystemTenantRegistryStore(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        RootPath = rootPath;
        _tenants = Path.Combine(rootPath, "registry", "tenants");
        _writeLock = Path.Combine(_tenants, "write.lock");
    }

    /// <summary>The root folder of the file stores.</summary>
    public string RootPath { get; }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<TenantEntry>>> GetTenantsAsync(CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () => FailureOr<IReadOnlyList<TenantEntry>>.ForValue(
            Directory.Exists(_tenants)
                ? [.. Directory.EnumerateFiles(_tenants, "*.json").Select(ReadFile).OrderBy(static entry => entry.Tenant.Value, StringComparer.Ordinal)]
                : [])));

    /// <inheritdoc />
    public ValueTask<FailureOr<TenantEntry?>> GetTenantAsync(TenantId tenant, CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () =>
        {
            var path = PathOf(tenant);
            return FailureOr<TenantEntry?>.ForValue(File.Exists(path) ? ReadFile(path) : null);
        }));

    /// <inheritdoc />
    public ValueTask<Failure?> SaveTenantAsync(TenantEntry entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ValueTask.FromResult(FileFailures.Run(RootPath, () => entry.Revision == 1 ? Create(entry) : Replace(entry)));
    }

    /// <inheritdoc />
    public ValueTask<Failure?> DeleteTenantAsync(TenantId tenant, CancellationToken ct) =>
        ValueTask.FromResult(FileFailures.Run(RootPath, () => Delete(PathOf(tenant))));

    private string PathOf(TenantId tenant)
    {
        var path = Path.Combine(_tenants, $"{FileNames.Escape(tenant.Value)}.json");
        FileFailures.ThrowIfANameIsTooLong(path);
        return path;
    }

    private TenantEntry ReadFile(string path)
    {
        using var stream = File.OpenRead(path);
        return VersionedFile.Read(stream, FileStoreJsonContext.Default.TenantEntry, RootPath, path);
    }

    private Failure? Create(TenantEntry entry) =>
        MessageFiles.TryCreate(PathOf(entry.Tenant), VersionedFile.Write(entry, FileStoreJsonContext.Default.TenantEntry)) ? null : Conflict(entry);

    private Failure? Replace(TenantEntry entry)
    {
        var path = PathOf(entry.Tenant);
        using var writeLock = LockOrThrow();
        if (!File.Exists(path) || ReadFile(path).Revision != entry.Revision - 1)
        {
            return Conflict(entry);
        }

        MessageFiles.Overwrite(path, VersionedFile.Write(entry, FileStoreJsonContext.Default.TenantEntry));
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

    /// <summary>Takes the write lock of the tenants, or throws <see cref="IOException"/>, which gives <see cref="FailureTypes.Unavailable"/>.</summary>
    private FileStream LockOrThrow() =>
        MessageFiles.TryLock(_writeLock) ?? throw new IOException("Another writer of the tenant registry holds its write lock. Save the tenant again.");

    private static Failure Conflict(TenantEntry entry) =>
        new(FailureTypes.Conflict, $"The save of the revision {entry.Revision} of the tenant {entry.Tenant.Value} needs the stored revision {entry.Revision - 1}, and the store has another revision. Read the tenant again, and save the change on its stored revision.");
}
