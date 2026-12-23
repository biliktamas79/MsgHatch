Part of the [MsgHatch store guide](../stores.md).

# 3. SQLite stores

`MsgHatch.Data.Sqlite` keeps the inbox and the outbox in one SQLite file (D55). `UseSqliteStores(connectionString)` selects them, and `UseSqliteSubscriptionStore()` can share the same file.

The subscription store is in [section 3.6](subscriptions.md#36-sqlite), the registry settings store is in [section 3.7](registries.md#37-sqlite), and the tenant registry store is in [section 3.7.1](registries.md#371-sqlite).

## 3.1 Tables

The table and column names are the C# property names (D56):

| Table | Columns |
|---|---|
| `MsgHatchSchema` | `Version`: the schema version 1 (section 3.8) |
| `MsgHatchInbox` | `Sequence INTEGER PRIMARY KEY`, `TenantId`, `Id`, with `UNIQUE (TenantId, Id)`, the columns of `DeliveryState`, `SchemaVersion`, `ContentType`, `ContentVersion`, `Flags`, `TraceParent`, `Content` (the event as JSON), and `ClaimCount` |
| `MsgHatchOutbox` | `Sequence INTEGER PRIMARY KEY`, `Id TEXT UNIQUE`, `TenantId`, the columns of `DeliveryState`, `SchemaVersion`, `SourceMessageId`, `MessageType`, `Channel`, `TargetKind`, `TargetId`, `ContentType`, `ContentVersion`, `Flags`, `TraceParent`, `TraceType`, `Trace`, `Content` (the envelope as JSON), `Tries` (a JSON array), and `ClaimCount` |
| `MsgHatchChannelState` | `Channel`, `Version`, `Kind`, `SinceUtc`, `PreviousKind`, `PreviousDurationMs` (an integer), `Reason`, `NextCheckAtUtc`, `ErrorCode`, `ErrorName`, and `Note`, with `PRIMARY KEY (Channel, Version)`: one row for each state of a channel (D277) |
| `MsgHatchChannelEntry` | `Channel TEXT PRIMARY KEY`, `DisplayName`, `Description`, `Enabled` (0 or 1), `Revision`, and `LastModifiedAtUtc`: one row for each channel entry (section 4.20 of the design) |
| `MsgHatchMessageTypeEntry` | `Type TEXT PRIMARY KEY`, `DisplayName`, `Description`, `Enabled` (0 or 1), `DisabledChannels` (a JSON array of channel names), `Revision`, and `LastModifiedAtUtc`: one row for each message type entry (section 4.20 of the design) |
| `MsgHatchTenantEntry` | `Tenant TEXT PRIMARY KEY`, `DisplayName`, `Description`, `Revision`, and `LastModifiedAtUtc`: one row for each tenant of the tenant registry ([section 1.12](registries.md#112-rules-for-each-store)) |

- The partial index `(NextTryAtUtc) WHERE Status = 'Pending'` of the inbox and `(Channel, NextTryAtUtc) WHERE Status = 'Pending'` of the outbox hold only the backlog and the claimed messages (D104).
- No index holds `Flags` (D375). A bit test cannot seek in an index, so `DeleteTestDataAsync` scans the table (checked fact of phase 64).
- From phase 64, the partial index `IX_MsgHatchOutbox_Purge` on `(COALESCE(LastTryAtUtc, CreatedAtUtc)) WHERE Status IN ('Done', 'Failed', 'Cancelled')` gives the finished messages of the outbox in the order of the purge, so the purge reads only the oldest finished messages and needs no sort (D385). With no index, SQLite scans the table and sorts in a temporary B-tree (checked fact). The inbox has no such index.
- The index `(TenantId, CreatedAtUtc, Id)` of each message table serves the pages of a query. The indexes `(TenantId, TargetKind, TargetId, CreatedAtUtc)` and `(SourceMessageId)` of the outbox serve the filters of a target and of an event. They come with `CREATE INDEX IF NOT EXISTS`, so they changed no schema version.
- A query is one `SELECT` with `ORDER BY CreatedAtUtc DESC, Id DESC LIMIT @limit`, and the cursor in the `WHERE` clause. A retry and a cancel are each one `UPDATE` of the rows of the ids, and the cancel of the outbox adds its try with `json_insert`. The retry sets `ClaimCount = IIF(Status = 'Failed', TryCount, ClaimCount)` (D515).
- A purge is one `DELETE` of the finished rows, in the order of their finish time, with `LIMIT @maxCount`. A count is one `SELECT` with `GROUP BY MessageType, Channel, Status, (Flags & 1) <> 0`.
- `Sequence` keeps the add order. The SQLite documentation says that `VACUUM` can change the `rowid` of a table with no `INTEGER PRIMARY KEY` (D144).
- Enum values are text, and `Flags` is an integer (D375). Times are ISO 8601 text in UTC, for example `2026-10-31T08:00:00.0000000Z` (D57).
- The tables have no `NOT NULL` constraint, because `INSERT OR IGNORE` also skips a row that breaks a `NOT NULL` constraint, with no error. This includes `ClaimCount INTEGER`, the last column of each message table, which the store writes at each add (D515, D602).
- The registry tables of phase 16 come with `CREATE TABLE IF NOT EXISTS`, so a database of an earlier phase gets them at its first open, and they changed no schema version.

## 3.2 Message format

- `AddAsync` writes the whole message with `MsgHatchJson` (D143). SQLite takes the event or the envelope, the route trace, and the trace discriminator out of that document into their columns, with `json_extract`.
- To read a message, one SQL expression puts the columns back into one document with `json_object`, and `MsgHatchJson` reads it as the closed type.
- A column with invalid JSON goes into the document as a JSON string. So one edited row gives the error of that row, and does not fail the whole claim.

## 3.3 Publish tries

`RecordTryAsync` is one statement:

```sql
UPDATE MsgHatchOutbox
SET Tries = json_insert(Tries, '$[#]', json_object('tryNumber', @tryNumber, ...)), TryCount = @tryNumber, ...
WHERE Id = @id AND TryCount = @tryNumber - 1
```

- A changed row count of 0 means that the try is already recorded, or that the message is not stored (D27).
- Only then a second statement reads whether the id is stored. An id that is not stored gives `FailureTypes.NotFound`.

## 3.4 Claim pattern

1. With no write lock, the claim reads `MIN(NextTryAtUtc)` of the pending rows, of its channel for the outbox. The outbox claim also reads the latest row of its channel in `MsgHatchChannelState`. With a down row, it claims nothing, and returns the row as `ClaimResult.Down` (D106). With no due row, it returns the minimum as `NextDueAtUtc`.
2. Else it starts a `BEGIN IMMEDIATE` transaction, which holds the write lock from its start.
3. A first statement reads the first due rows in the claim order: `ORDER BY NextTryAtUtc, Sequence LIMIT @max` (D144).
4. A second statement leases these rows with `UPDATE ... SET NextTryAtUtc = @leaseUntilUtc, LeaseUntilUtc = @leaseUntilUtc, ClaimCount = ClaimCount + 1 WHERE Sequence IN (SELECT value FROM json_each(@sequences)) RETURNING ...`. `RETURNING` gives each row with its values after the update, so each claimed message has the new count (D515, checked fact of phase 80). SQLite gives the rows of `RETURNING` in an arbitrary order, so the store returns them in the order of the first statement.
5. When the first statement reads fewer than `maxCount` rows, a third statement reads `MIN(NextTryAtUtc)` of the pending rows as `NextDueAtUtc`. Else `NextDueAtUtc` is now, because more rows can be due.

A claimed row that the code cannot read stays out of the result. A transient error, for example a newer version, keeps the row pending until the lease ends. A permanent error sets the status `Failed`, ends the lease, and writes `{ErrorName}: {message}` into `LastError`.

A release (D457, D462) opens one connection, and runs one `UPDATE` for each group of messages with the same lease end, and for the inbox also the same tenant: `SET NextTryAtUtc = @nowUtc, LeaseUntilUtc = NULL, ClaimCount = ClaimCount - 1 WHERE LeaseUntilUtc = @leaseUntilUtc AND Id IN (SELECT value FROM json_each(@ids))`, with `TenantId = @tenantId` for the inbox. A message with no lease end gives no update. The count is the sum of the changed rows.

A state row is one `INSERT OR IGNORE`, and a changed row count of 0 means that another caller added the version first. `TryStartChannelCheckAsync` is one `UPDATE` of the latest version with the condition `NextCheckAtUtc <= @now`. A changed row count of 1 means that this caller runs the health check. The table `MsgHatchChannelDown` of a database of an earlier phase stays unused, with no data migration.

## 3.5 Two parts and the tenant field

- `SqliteInboxStore` and `SqliteOutboxStore` are the dispatch stores. `For(key)` gives the tenant store of a key.
- The tenant is the column `TenantId`. The store writes an empty text for no tenant, so a unique index treats "no tenant" as one value.
- `UNIQUE (TenantId, Id)` of the inbox lets two tenants give the same message id. The claim uses `Sequence`, not the id.
- `AddAsync` uses `INSERT OR IGNORE` in one transaction for the batch, so a second add of an id changes nothing.

## 3.8 Connections, versioning, and limits

- Each operation opens its own connection. `Microsoft.Data.Sqlite` pools the connections.
- The first operation in the process sets `PRAGMA journal_mode = WAL`, reads the schema version, and creates the tables with `CREATE TABLE IF NOT EXISTS`, one time for each connection string.
- A busy database waits through the command timeout, the `Default Timeout` of the connection string, 30 seconds by default (checked fact of phase 8). Each open of a connection sets `PRAGMA busy_timeout` to the command timeout, so SQLite waits for the lock with sleeps of 1 to 100 ms, and a writer gets the lock soon after it is free (D342). Without the pragma, `Microsoft.Data.Sqlite` sleeps 150 ms before each new try, and a writer can lose the lock many times in a row. After the command timeout, the store gives `FailureTypes.Unavailable`.
- A SQLite error gives an error type by its primary result code (D-14 of D385). `SQLITE_READONLY`, `SQLITE_PERM`, and `SQLITE_AUTH` give `FailureTypes.Rejected`. `SQLITE_CORRUPT` and `SQLITE_NOTADB` give `FailureTypes.SerializationFailed`. Each other code, for example `SQLITE_BUSY`, gives `FailureTypes.Unavailable`. So a sender does not try again an error that a retry cannot fix.
- A null query or a null list of ids throws `ArgumentNullException` before the store opens a connection (D-14 of D385).
- The version of the store schema is in `MsgHatchSchema`. The first connection of the process to a database reads its highest version before it creates the tables. A version that is newer than the code gives `FailureTypes.UnsupportedVersion` for each operation, and the next operation reads the version again (D376). The subscription store reads `MsgHatchSubscriptionSchema` in the same way.
- `SqliteSchema` gets the version of its schema from its owner. The schema of the core stores and the subscription schema have the version 1, and no upgrade script, because each stored format starts at the version 1 with the release 1.0.0 (D602). A database of 0.27.0 to 0.28.4 has the version 2, so it gives `FailureTypes.UnsupportedVersion`. The first change of a SQLite schema after 1.0.0 brings back the upgrade loop of D515 and its 3 tests from the commit `bfd5a624`.
- The first connection reads the stored version in one transaction that starts with `BEGIN IMMEDIATE`, so no instance decides on a version that another instance changes. A new version table gets the version of the code. The version of each message is in the columns `SchemaVersion` and `ContentVersion`, and the version of a route trace is in `TraceType`.
- The database file must be on a local disk. The stores do not create the folder of the file. SQLite works only for processes on one machine.

## 3.9 A file for each tenant

`UseSqliteTenantStores` keeps one database file for each tenant ([section 1.11](rules.md#111-a-storage-for-each-tenant), D125), with the selected tenant source (D393). `SqliteTenantStoreOptions` binds from the section `SqliteTenants` under the root of `AddMsgHatch`, by default `MsgHatch:SqliteTenants`:

| Option | Example | Rule |
|---|---|---|
| `TenantConnectionString` | `Data Source=data/msghatch-{tenant}.db` | Required. It must contain `{tenant}`. |
| `SystemConnectionString` | `Data Source=data/msghatch.db` | Required. It must not contain `{tenant}`. |

- The store puts the tenant id into `{tenant}` with the escape of the file stores (D172): `Uri.EscapeDataString`, then each capital letter A to Z as `^` and the small letter, and each `.` as `%2E` (D359). So the tenant `a|b` gives `msghatch-a%7^cb.db`, the tenants `Acme` and `acme` give `msghatch-^acme.db` and `msghatch-acme.db`, and the tenant `acme.com` gives `msghatch-acme%2Ecom.db`. From phase 79, a tenant with the name of a Windows device gets its first letter escaped, for example `msghatch-%6^eul.db` for `nul` (D493, [section 2.2](file-system.md#22-message-format)), so a file of such a tenant of an earlier version needs a rename.
- `SqliteInboxStore` and `SqliteOutboxStore` are keyed singletons with `KeyedService.AnyKey`, one instance for each key, on the file of that key. The tenant store of a key is `For(key)` of that instance.
- The system file holds the messages with no tenant, the state rows of the channels, and the registry settings of `SqliteRegistrySettingsStore`.
- Each file has the full schema of section 3.1, and the store creates it at the first operation on the file. So the first claim makes the file of each tenant of the tenant source.
- `UseSqliteTenantSubscriptionStore` of `MsgHatch.Subscriptions.Data.Sqlite` keeps the subscriptions of each key in the file of that key, with the same options.
- A setup with `UseSqliteStores` and `UseSqliteTenantStores` fails the startup validation, because two methods select the stores (D62). A value in code in both `UseSqliteTenantStores` and `UseSqliteTenantSubscriptionStore` fails it too (D150).
