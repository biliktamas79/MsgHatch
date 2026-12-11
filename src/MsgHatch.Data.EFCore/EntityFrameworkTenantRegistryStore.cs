using Microsoft.EntityFrameworkCore;
using MsgHatch.Data.EFCore.Model;
using MsgHatch.Data.EFCore.Registry;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Data.EFCore;

/// <summary>
/// The tenant registry on EF Core (D391, section 4.26): one row of <c>TenantEntry</c> for each tenant, with the tenant id
/// as the key, in the collation of the options. A lookup reads one row by its key. A new entry is an insert, and a key that
/// is already stored gives <see cref="FailureTypes.Conflict"/>. A change is an update with the expected revision, and a changed
/// row count of 0 gives <see cref="FailureTypes.Conflict"/>.
/// </summary>
public sealed class EntityFrameworkTenantRegistryStore : ITenantRegistryStore
{
    private readonly StoreContexts<MsgHatchDbContext> _contexts;

    /// <summary>Makes the store on the contexts of a factory.</summary>
    /// <param name="contexts">The pooled factory of the contexts.</param>
    /// <param name="classifiers">
    /// The exception classifiers of the host (D141, D322). The store asks them before the dialect and its built-in mapping.
    /// Null means none.
    /// </param>
    public EntityFrameworkTenantRegistryStore(
        IDbContextFactory<MsgHatchDbContext> contexts, IEnumerable<IExceptionClassifier<MsgHatchDbContext>>? classifiers = null)
    {
        ArgumentNullException.ThrowIfNull(contexts);
        _contexts = new StoreContexts<MsgHatchDbContext>(contexts, classifiers);
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<TenantEntry>>> GetTenantsAsync(CancellationToken ct) =>
        _contexts.RunAsync<IReadOnlyList<TenantEntry>>(
            async context =>
            {
                var rows = await context.TenantEntries.AsNoTracking().ToListAsync(ct);
                return FailureOr<IReadOnlyList<TenantEntry>>.ForValue([.. rows.OrderBy(static row => row.Tenant, StringComparer.Ordinal).Select(EntryOf)]);
            },
            ct);

    /// <inheritdoc />
    public ValueTask<FailureOr<TenantEntry?>> GetTenantAsync(TenantId tenant, CancellationToken ct)
    {
        var id = tenant.Value;
        return _contexts.RunAsync<TenantEntry?>(
            async context =>
            {
                var row = await context.TenantEntries.AsNoTracking().FirstOrDefaultAsync(row => row.Tenant == id, ct);
                return FailureOr<TenantEntry?>.ForValue(row is null ? null : EntryOf(row));
            },
            ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> SaveTenantAsync(TenantEntry entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var id = entry.Tenant.Value;
        return entry.Revision == 1
            ? InsertAsync(
                new TenantEntryRow
                {
                    Tenant = id, DisplayName = entry.DisplayName, Description = entry.Description, Revision = entry.Revision,
                    LastModifiedAtUtc = entry.LastModifiedAtUtc,
                },
                ct)
            : _contexts.RunAsync(
                async context => await context.TenantEntries.Where(row => row.Tenant == id && row.Revision == entry.Revision - 1).ExecuteUpdateAsync(
                    set => set
                        .SetProperty(static row => row.DisplayName, entry.DisplayName)
                        .SetProperty(static row => row.Description, entry.Description)
                        .SetProperty(static row => row.Revision, entry.Revision)
                        .SetProperty(static row => row.LastModifiedAtUtc, entry.LastModifiedAtUtc),
                    ct) == 1 ? null : StoredRevisionIsNotThePrevious(),
                ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> DeleteTenantAsync(TenantId tenant, CancellationToken ct)
    {
        var id = tenant.Value;
        return _contexts.RunAsync(
            async context =>
            {
                await context.TenantEntries.Where(row => row.Tenant == id).ExecuteDeleteAsync(ct);
                return (Failure?)null;
            },
            ct);
    }

    /// <summary>
    /// Inserts the row of a new entry. A failed insert of a key that is stored gives <see cref="FailureTypes.Conflict"/>, so of
    /// two writers only one creates the entry. Each other failed insert gives the error of the dialect.
    /// </summary>
    private ValueTask<Failure?> InsertAsync(TenantEntryRow row, CancellationToken ct) =>
        _contexts.RunAsync(
            async context =>
            {
                context.Add(row);
                try
                {
                    await context.SaveChangesAsync(ct);
                    return null;
                }
                catch (DbUpdateException)
                {
                    if (await context.TenantEntries.AnyAsync(stored => stored.Tenant == row.Tenant, ct))
                    {
                        return StoredRevisionIsNotThePrevious();
                    }

                    throw;
                }
            },
            ct);

    private static Failure StoredRevisionIsNotThePrevious() =>
        new(FailureTypes.Conflict, "The save of a tenant needs the stored revision one less than the revision of the entry, and another writer saved or deleted the tenant first. Read the tenant again, and save the change on its stored revision.");

    /// <exception cref="ArgumentException">The row has an invalid tenant id.</exception>
    private static TenantEntry EntryOf(TenantEntryRow row) =>
        new()
        {
            Tenant = new TenantId(row.Tenant),
            DisplayName = row.DisplayName,
            Description = row.Description,
            Revision = row.Revision,
            LastModifiedAtUtc = row.LastModifiedAtUtc,
        };
}
