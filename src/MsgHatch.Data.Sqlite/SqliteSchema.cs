using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Data.Sqlite;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Data.Sqlite;

/// <summary>
/// The schema of a SQLite store (section 4.5, D55, D56). The first connection to a database in the process sets the WAL
/// journal, reads the highest version of the version table of the schema, and then runs the create script of the schema,
/// one time for each connection string. A version that is newer than the code gives <see cref="Errors.UnsupportedVersion"/>
/// through <see cref="SqliteFailures"/>, and the next connection reads the version again (D376). <see cref="Core"/> is
/// the schema of the inbox and the outbox, with the table and column names of the C# properties and the schema version 1.
/// A store with tables of its own, for example the subscription store, has its own schema with its own version table, so
/// the stores can share one database file.
/// </summary>
/// <param name="versionTable">The table of the schema version. A new table gets the version 1.</param>
/// <param name="create">The create script. Each statement in it can run again with no change.</param>
internal sealed class SqliteSchema(string versionTable, string create)
{
    private const long _currentVersion = 1;

    public static readonly SqliteSchema Core = new("MsgHatchSchema", """
        CREATE TABLE IF NOT EXISTS MsgHatchInbox (
            Sequence INTEGER PRIMARY KEY, TenantId TEXT, Id TEXT, Status TEXT, TryCount INTEGER, MaxTryCount INTEGER,
            CreatedAtUtc TEXT, LastTryAtUtc TEXT, NextTryAtUtc TEXT, LeaseUntilUtc TEXT, ExpiresAtUtc TEXT, LastError TEXT,
            SchemaVersion INTEGER, ContentType TEXT, ContentVersion INTEGER, Flags INTEGER, TraceParent TEXT, Content TEXT,
            UNIQUE (TenantId, Id));
        CREATE INDEX IF NOT EXISTS IX_MsgHatchInbox_Due ON MsgHatchInbox (NextTryAtUtc) WHERE Status = 'Pending';
        CREATE INDEX IF NOT EXISTS IX_MsgHatchInbox_Created ON MsgHatchInbox (TenantId, CreatedAtUtc, Id);
        CREATE TABLE IF NOT EXISTS MsgHatchOutbox (
            Sequence INTEGER PRIMARY KEY, Id TEXT UNIQUE, TenantId TEXT, Status TEXT, TryCount INTEGER, MaxTryCount INTEGER,
            CreatedAtUtc TEXT, LastTryAtUtc TEXT, NextTryAtUtc TEXT, LeaseUntilUtc TEXT, ExpiresAtUtc TEXT, LastError TEXT,
            SchemaVersion INTEGER, SourceMessageId TEXT, MessageType TEXT, Channel TEXT, TargetKind TEXT, TargetId TEXT,
            ContentType TEXT, ContentVersion INTEGER, Flags INTEGER, TraceParent TEXT, TraceType TEXT, Trace TEXT,
            Content TEXT, Tries TEXT DEFAULT '[]');
        CREATE INDEX IF NOT EXISTS IX_MsgHatchOutbox_Due ON MsgHatchOutbox (Channel, NextTryAtUtc) WHERE Status = 'Pending';
        CREATE INDEX IF NOT EXISTS IX_MsgHatchOutbox_Created ON MsgHatchOutbox (TenantId, CreatedAtUtc, Id);
        CREATE INDEX IF NOT EXISTS IX_MsgHatchOutbox_Target ON MsgHatchOutbox (TenantId, TargetKind, TargetId, CreatedAtUtc);
        CREATE INDEX IF NOT EXISTS IX_MsgHatchOutbox_Source ON MsgHatchOutbox (SourceMessageId);
        CREATE INDEX IF NOT EXISTS IX_MsgHatchOutbox_Purge ON MsgHatchOutbox (COALESCE(LastTryAtUtc, CreatedAtUtc))
            WHERE Status IN ('Done', 'Failed', 'Cancelled');
        CREATE TABLE IF NOT EXISTS MsgHatchChannelState (
            Channel TEXT, Version INTEGER, Kind TEXT, SinceUtc TEXT, PreviousKind TEXT, PreviousDurationMs INTEGER, Reason TEXT,
            NextCheckAtUtc TEXT, ErrorCode INTEGER, ErrorName TEXT, Note TEXT, PRIMARY KEY (Channel, Version));
        CREATE TABLE IF NOT EXISTS MsgHatchChannelEntry (
            Channel TEXT PRIMARY KEY, DisplayName TEXT, Description TEXT, Enabled INTEGER, Revision INTEGER,
            LastModifiedAtUtc TEXT);
        CREATE TABLE IF NOT EXISTS MsgHatchMessageTypeEntry (
            Type TEXT PRIMARY KEY, DisplayName TEXT, Description TEXT, Enabled INTEGER, DisabledChannels TEXT, Revision INTEGER,
            LastModifiedAtUtc TEXT);
        CREATE TABLE IF NOT EXISTS MsgHatchTenantEntry (
            Tenant TEXT PRIMARY KEY, DisplayName TEXT, Description TEXT, Revision INTEGER, LastModifiedAtUtc TEXT);
        """);

    private readonly ConcurrentDictionary<string, bool> _created = new(StringComparer.Ordinal);

    /// <summary>Opens a connection from the pool of <c>Microsoft.Data.Sqlite</c>, and creates the schema at the first one.</summary>
    public SqliteConnection Open(string connectionString)
    {
        var connection = new SqliteConnection(connectionString);
        try
        {
            connection.Open();
            WaitInSqliteWhileBusy(connection);
            CreateOnce(connection, connectionString);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Lets SQLite wait for a busy write lock for the command timeout of the connection string, with sleeps of 1 to 100 ms.
    /// <c>Microsoft.Data.Sqlite</c> sets no busy timeout, and tries a busy statement again only after a sleep of 150 ms,
    /// so a writer can lose the lock to the other writers many times in a row.
    /// </summary>
    private static void WaitInSqliteWhileBusy(SqliteConnection connection)
    {
        var milliseconds = (int)Math.Min(connection.DefaultTimeout * 1000L, int.MaxValue);
        using var command = connection.Command(string.Create(CultureInfo.InvariantCulture, $"PRAGMA busy_timeout = {milliseconds};"));
        command.ExecuteNonQuery();
    }

    private void CreateOnce(SqliteConnection connection, string connectionString)
    {
        if (_created.ContainsKey(connectionString))
        {
            return;
        }

        ThrowWhenTheStoredVersionIsNewer(connection);
        using var command = connection.Command(create);
        command.ExecuteNonQuery();
        _created.TryAdd(connectionString, true);
    }

    /// <exception cref="InvalidDataException">The version table has a version that is newer than the code.</exception>
    private void ThrowWhenTheStoredVersionIsNewer(SqliteConnection connection)
    {
        using (var journal = connection.Command("PRAGMA journal_mode = WAL;"))
        {
            journal.ExecuteNonQuery();
        }

        using var command = connection.Command($"""
            CREATE TABLE IF NOT EXISTS {versionTable} (Version INTEGER);
            INSERT INTO {versionTable} (Version) SELECT {_currentVersion} WHERE NOT EXISTS (SELECT 1 FROM {versionTable});
            SELECT MAX(Version) FROM {versionTable};
            """);
        if (command.ExecuteScalar() is long stored && stored > _currentVersion)
        {
            throw new InvalidDataException(
                string.Create(CultureInfo.InvariantCulture, $"The schema version in {versionTable} must be at most {_currentVersion}, the version of this code. It is {stored}. Update the MsgHatch packages to the version that wrote the database."));
        }
    }
}
