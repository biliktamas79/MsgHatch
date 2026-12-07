using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using MsgHatch.Domain.DependencyInjection;

namespace MsgHatch.Data.Sqlite.Tests.Unit.TestTypes;

/// <summary>
/// Shared by the SQLite store tests: a new database file for each test in the temporary folder <c>msghatch-tests</c>,
/// with its connection string from a configuration layer (D65), and the reads of its raw rows.
/// </summary>
public static class TestDatabases
{
    /// <summary>The options of a new database file, bound from the section <c>MsgHatch:Sqlite</c> of an in-memory configuration.</summary>
    public static SqliteStoreOptions NewOptions() => Bind(NewSection());

    /// <summary>The configuration section of a new database file, with a command timeout of 5 seconds.</summary>
    public static Dictionary<string, string?> NewSection()
    {
        var folder = Path.Combine(Path.GetTempPath(), "msghatch-tests");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"{Guid.NewGuid():N}.db");
        return new() { ["MsgHatch:Sqlite:ConnectionString"] = $"Data Source={file};Default Timeout=5" };
    }

    /// <summary>Closes the pooled connections of the database, and deletes its file with its WAL files.</summary>
    public static void Delete(string connectionString)
    {
        using (var connection = new SqliteConnection(connectionString))
        {
            SqliteConnection.ClearPool(connection);
        }

        var file = new SqliteConnectionStringBuilder(connectionString).DataSource;
        File.Delete(file);
        File.Delete($"{file}-wal");
        File.Delete($"{file}-shm");
    }

    /// <summary>Closes the pooled connections of one connection string, for a test that opens a database with 2 connection strings.</summary>
    public static void ClosePool(string connectionString)
    {
        using var connection = new SqliteConnection(connectionString);
        SqliteConnection.ClearPool(connection);
    }

    public static SqliteConnection Open(string connectionString)
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    /// <summary>The values of each row of a query as text, in the order of the rows. A NULL value is null.</summary>
    public static List<string?[]> Rows(string connectionString, string sql)
    {
        using var connection = Open(connectionString);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<string?[]>();
        while (reader.Read())
        {
            rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(column => reader.IsDBNull(column) ? null : reader.GetString(column))]);
        }

        return rows;
    }

    public static int Execute(string connectionString, string sql)
    {
        using var connection = Open(connectionString);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteNonQuery();
    }

    /// <summary>
    /// A second connection that holds a <c>BEGIN IMMEDIATE</c> transaction with one change, until the test commits or disposes
    /// it. Its commit does not flush the disk, so the time of a writer that waits for the lock holds no flush of this commit.
    /// </summary>
    public static HeldWrite HoldWrite(string connectionString, string sql)
    {
        var connection = Open(connectionString);
        using (var noFlush = connection.CreateCommand())
        {
            noFlush.CommandText = "PRAGMA synchronous = OFF;";
            noFlush.ExecuteNonQuery();
        }

        var transaction = connection.BeginTransaction(deferred: false);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
        return new HeldWrite(connection, transaction);
    }

    /// <summary>
    /// The inbox and the outbox of the schema version 1, as MsgHatch 0.26.0 created them, with the version row 1 (D515).
    /// The tables have no column <c>ClaimCount</c>.
    /// </summary>
    public const string SchemaVersion1 = """
        CREATE TABLE MsgHatchSchema (Version INTEGER);
        INSERT INTO MsgHatchSchema (Version) VALUES (1);
        CREATE TABLE MsgHatchInbox (
            Sequence INTEGER PRIMARY KEY, TenantId TEXT, Id TEXT, Status TEXT, TryCount INTEGER, MaxTryCount INTEGER,
            CreatedAtUtc TEXT, LastTryAtUtc TEXT, NextTryAtUtc TEXT, LeaseUntilUtc TEXT, ExpiresAtUtc TEXT, LastError TEXT,
            SchemaVersion INTEGER, ContentType TEXT, ContentVersion INTEGER, Flags INTEGER, TraceParent TEXT, Content TEXT,
            UNIQUE (TenantId, Id));
        CREATE INDEX IX_MsgHatchInbox_Due ON MsgHatchInbox (NextTryAtUtc) WHERE Status = 'Pending';
        CREATE INDEX IX_MsgHatchInbox_Created ON MsgHatchInbox (TenantId, CreatedAtUtc, Id);
        CREATE TABLE MsgHatchOutbox (
            Sequence INTEGER PRIMARY KEY, Id TEXT UNIQUE, TenantId TEXT, Status TEXT, TryCount INTEGER, MaxTryCount INTEGER,
            CreatedAtUtc TEXT, LastTryAtUtc TEXT, NextTryAtUtc TEXT, LeaseUntilUtc TEXT, ExpiresAtUtc TEXT, LastError TEXT,
            SchemaVersion INTEGER, SourceMessageId TEXT, MessageType TEXT, Channel TEXT, TargetKind TEXT, TargetId TEXT,
            ContentType TEXT, ContentVersion INTEGER, Flags INTEGER, TraceParent TEXT, TraceType TEXT, Trace TEXT,
            Content TEXT, Tries TEXT DEFAULT '[]');
        CREATE INDEX IX_MsgHatchOutbox_Due ON MsgHatchOutbox (Channel, NextTryAtUtc) WHERE Status = 'Pending';
        CREATE INDEX IX_MsgHatchOutbox_Created ON MsgHatchOutbox (TenantId, CreatedAtUtc, Id);
        CREATE INDEX IX_MsgHatchOutbox_Target ON MsgHatchOutbox (TenantId, TargetKind, TargetId, CreatedAtUtc);
        CREATE INDEX IX_MsgHatchOutbox_Source ON MsgHatchOutbox (SourceMessageId);
        CREATE INDEX IX_MsgHatchOutbox_Purge ON MsgHatchOutbox (COALESCE(LastTryAtUtc, CreatedAtUtc))
            WHERE Status IN ('Done', 'Failed', 'Cancelled');
        """;

    public const string InboxColumnsOfVersion1 =
        "TenantId, Id, Status, TryCount, MaxTryCount, CreatedAtUtc, LastTryAtUtc, NextTryAtUtc, LeaseUntilUtc, ExpiresAtUtc, LastError, "
        + "SchemaVersion, ContentType, ContentVersion, Flags, TraceParent, Content";

    public const string OutboxColumnsOfVersion1 =
        "Id, TenantId, Status, TryCount, MaxTryCount, CreatedAtUtc, LastTryAtUtc, NextTryAtUtc, LeaseUntilUtc, ExpiresAtUtc, LastError, "
        + "SchemaVersion, SourceMessageId, MessageType, Channel, TargetKind, TargetId, ContentType, ContentVersion, Flags, TraceParent, "
        + "TraceType, Trace, Content, Tries";

    /// <summary>A new database file with the inbox and the outbox of the schema version 1, and its connection string.</summary>
    public static string NewDatabaseOfVersion1()
    {
        var connectionString = NewOptions().ConnectionString;
        Execute(connectionString, SchemaVersion1);
        return connectionString;
    }

    /// <summary>Copies the given columns of each row of a table from the database of another connection string.</summary>
    public static void CopyRows(string fromConnectionString, string toConnectionString, string table, string columns)
    {
        var source = new SqliteConnectionStringBuilder(fromConnectionString).DataSource;
        Execute(
            toConnectionString,
            $"ATTACH DATABASE '{source}' AS source; INSERT INTO {table} ({columns}) SELECT {columns} FROM source.{table}; DETACH DATABASE source;");
    }

    /// <summary>The number of the columns with a name in a table, as the text 0 or 1.</summary>
    public static string? ColumnCount(string connectionString, string table, string column) =>
        Rows(connectionString, $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'")[0][0];

    /// <summary>The documents of a query, or none when the store has not created its tables yet.</summary>
    public static IEnumerable<byte[]> Documents(string connectionString, string table, string sql) =>
        Rows(connectionString, $"SELECT name FROM sqlite_master WHERE type = 'table' AND name = '{table}'").Count == 0
            ? []
            : Rows(connectionString, sql).Select(static row => System.Text.Encoding.UTF8.GetBytes(row[0]!));

    private static SqliteStoreOptions Bind(Dictionary<string, string?> section) =>
        new ConfigurationBuilder().AddInMemoryCollection(section).Build()
            .GetSection($"{MsgHatchOptions.DefaultSectionKey}:{SqliteStoreOptions.SectionKey}").Get<SqliteStoreOptions>()!;
}
