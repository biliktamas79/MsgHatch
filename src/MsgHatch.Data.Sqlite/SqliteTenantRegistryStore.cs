using Microsoft.Data.Sqlite;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Data.Sqlite;

/// <summary>
/// The tenant registry in SQLite (D391, section 4.26): one row of <c>MsgHatchTenantEntry</c> for each tenant, with the
/// tenant id as the primary key. A lookup reads one row by its key. A new entry is an <c>INSERT OR IGNORE</c>, and a change
/// is an <c>UPDATE</c> with the expected revision. A changed row count of 0 gives <see cref="FailureTypes.Conflict"/>. The store
/// shares the database and the schema of the inbox and the outbox. The new table changes no schema version, because an
/// older instance reads no tenant table.
/// </summary>
public sealed class SqliteTenantRegistryStore : ITenantRegistryStore
{
    private const string _columns = "Tenant, DisplayName, Description, Revision, LastModifiedAtUtc";

    private const string _insert = $"""
        INSERT OR IGNORE INTO MsgHatchTenantEntry ({_columns})
        VALUES (@tenant, @displayName, @description, @revision, @lastModifiedAtUtc)
        """;

    private const string _update = """
        UPDATE MsgHatchTenantEntry SET
            DisplayName = @displayName, Description = @description, Revision = @revision, LastModifiedAtUtc = @lastModifiedAtUtc
        WHERE Tenant = @tenant AND Revision = @revision - 1
        """;

    private static readonly SqliteSchema _schema = SqliteSchema.Core;

    /// <summary>Makes the store on a database.</summary>
    /// <param name="connectionString">The connection string of the database, for example <c>Data Source=msghatch.db</c>.</param>
    public SqliteTenantRegistryStore(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ConnectionString = connectionString;
    }

    /// <summary>The connection string of the database.</summary>
    public string ConnectionString { get; }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<TenantEntry>>> GetTenantsAsync(CancellationToken ct) =>
        ValueTask.FromResult(SqliteFailures.Run(() =>
        {
            using var connection = _schema.Open(ConnectionString);
            using var command = connection.Command($"SELECT {_columns} FROM MsgHatchTenantEntry");
            return FailureOr<IReadOnlyList<TenantEntry>>.ForValue([.. EntriesOf(command).OrderBy(static entry => entry.Tenant.Value, StringComparer.Ordinal)]);
        }, ct));

    /// <inheritdoc />
    public ValueTask<FailureOr<TenantEntry?>> GetTenantAsync(TenantId tenant, CancellationToken ct) =>
        ValueTask.FromResult(SqliteFailures.Run(() =>
        {
            using var connection = _schema.Open(ConnectionString);
            using var command = connection.Command($"SELECT {_columns} FROM MsgHatchTenantEntry WHERE Tenant = @tenant").With("@tenant", tenant.Value);
            return FailureOr<TenantEntry?>.ForValue(EntriesOf(command).FirstOrDefault());
        }, ct));

    /// <inheritdoc />
    public ValueTask<Failure?> SaveTenantAsync(TenantEntry entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ValueTask.FromResult(SqliteFailures.Run(() =>
        {
            using var connection = _schema.Open(ConnectionString);
            using var command = connection.Command(entry.Revision == 1 ? _insert : _update)
                .With("@tenant", entry.Tenant.Value)
                .With("@displayName", entry.DisplayName)
                .With("@description", entry.Description)
                .With("@revision", entry.Revision)
                .With("@lastModifiedAtUtc", SqliteValues.Time(entry.LastModifiedAtUtc));
            return command.ExecuteNonQuery() == 1
                ? null
                : new Failure(FailureTypes.Conflict, $"The save of the revision {entry.Revision} of the tenant {entry.Tenant.Value} needs the stored revision {entry.Revision - 1}, and the store has another revision. Read the tenant again, and save the change on its stored revision.");
        }, ct));
    }

    /// <inheritdoc />
    public ValueTask<Failure?> DeleteTenantAsync(TenantId tenant, CancellationToken ct) =>
        ValueTask.FromResult(SqliteFailures.Run(() =>
        {
            using var connection = _schema.Open(ConnectionString);
            using var command = connection.Command("DELETE FROM MsgHatchTenantEntry WHERE Tenant = @tenant").With("@tenant", tenant.Value);
            command.ExecuteNonQuery();
            return (Failure?)null;
        }, ct));

    private static List<TenantEntry> EntriesOf(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var entries = new List<TenantEntry>();
        while (reader.Read())
        {
            entries.Add(new TenantEntry
            {
                Tenant = new TenantId(reader.GetString(0)),
                DisplayName = TextOrNull(reader, 1),
                Description = TextOrNull(reader, 2),
                Revision = reader.GetInt32(3),
                LastModifiedAtUtc = SqliteValues.ParseTime(reader.GetString(4)),
            });
        }

        return entries;
    }

    private static string? TextOrNull(SqliteDataReader row, int column) => row.IsDBNull(column) ? null : row.GetString(column);
}
