Part of the [MsgHatch store guide](../stores.md).

# 4. EF Core stores

`MsgHatch.Data.EFCore` keeps the inbox, the outbox, the state rows of the channels, and the registry settings in a database through EF Core, on each relational EF Core provider (D120, D318). The package has no SQL text and no provider name. `UseEntityFrameworkStores(o => o.UseSqlite(connectionString))` selects the stores on a provider with no MsgHatch package. The SQL Server package `MsgHatch.Data.EFCore.SqlServer` selects them with `UseEntityFrameworkSqlServerStores(connectionString)`, the PostgreSQL package `MsgHatch.Data.EFCore.PostgreSql` with `UseEntityFrameworkPostgreSqlStores(connectionString)`, and the MySQL package `MsgHatch.Data.EFCore.MySql` with `UseEntityFrameworkMySqlStores(connectionString)`. `MsgHatch.Subscriptions.Data.EFCore` adds the subscription store with `UseEntityFrameworkSubscriptionStore(o => o.UseSqlite(connectionString))`, `MsgHatch.Subscriptions.Data.EFCore.SqlServer` with `UseEntityFrameworkSqlServerSubscriptionStore(connectionString)`, `MsgHatch.Subscriptions.Data.EFCore.PostgreSql` with `UseEntityFrameworkPostgreSqlSubscriptionStore(connectionString)`, and `MsgHatch.Subscriptions.Data.EFCore.MySql` with `UseEntityFrameworkMySqlSubscriptionStore(connectionString)`.

The base package has feature folders, and the path of each folder is its namespace (D50):

| Folder | Types |
|---|---|
| The root | The types that a host uses: the three stores, `EntityFrameworkStoreOptions` with its validator, and `MsgHatchDbContext` |
| `DependencyInjection` | The setup methods and the migration step |
| `Messages` | The rows of the inbox, the outbox, and the channel states, with the queries, the claims, the documents, and the publish tries |
| `Registry` | The rows of the registry settings |
| `Model` | The column rules, the options of a context, and the error boundary of the operations |
| `Providers` | The API of a provider package: `IEntityFrameworkStoreDialect`, `EntityFrameworkStoreDialectExtensions`, and `ClaimStatementNames` |
| `Migrations` | The base classes of the migrations of a provider package, and the migrations assembly of the contexts |

The subscription store is in [section 4.6](subscriptions.md#46-ef-core), the registry settings store is in [section 4.7](registries.md#47-ef-core), and the tenant registry store is in [section 4.7.1](registries.md#471-ef-core). The dialect contract is in [section 4.8](ef-core-providers.md#48-dialect-contract), and the schema migrations are in [section 4.9](ef-core-providers.md#49-schema-migrations).

## 4.1 Model and tables

`MsgHatchDbContext` maps the tables of [section 3.1](sqlite.md#31-tables) with the same column names, in the schema of `EntityFrameworkStoreOptions.Schema`. The options bind from the section `EntityFramework` under the root of `AddMsgHatch`, by default `MsgHatch:EntityFramework`, and the default schema is `msghatch`. The schema keeps the tables apart from the tables of the host, so the table names have no prefix `MsgHatch`: `Inbox`, `Outbox`, `ChannelState`, `ChannelEntry`, `MessageTypeEntry`, and from phase 66 `TenantEntry` (D321, D391). A name such as `msghatch.MsgHatchOutbox` repeats the schema. The names keep PascalCase on each provider. The SQLite and MongoDB stores keep the prefix, because their databases have no schemas. In MySQL a schema is a database, so the MySQL dialect gives `HasSchemas` false, and the tables keep the prefix in the database of the connection: `MsgHatchInbox`, `MsgHatchOutbox`, `MsgHatchChannelState`, `MsgHatchChannelEntry`, `MsgHatchMessageTypeEntry`, and `MsgHatchTenantEntry` (D326). The option `Schema` then has no effect, so the startup validation fails when it is not the default `msghatch`. There is no table `MsgHatchSchema`: the history table of the migrations of each context keeps the version of its schema ([section 4.9](ef-core-providers.md#49-schema-migrations)). SQLite has no schemas, so EF Core ignores the schema there.

| Value | Column | Rule |
|---|---|---|
| `Sequence` | `bigint` identity, the primary key of a message table (`INTEGER PRIMARY KEY AUTOINCREMENT` on SQLite) | It keeps the add order (D144). |
| A tenant, company, user, or target id | `nvarchar(256)` (`character varying(256)` on PostgreSQL, `varchar(256)` in `utf8mb4` on MySQL) | An empty text means no tenant. An id must be case-sensitive, so two tenants that differ only in case stay apart (D178). |
| A message id | `char(36)` in the format `D` (`character(36)` on PostgreSQL, `varchar(36)` on MySQL, because MySqlConnector reads a `char(36)` column as a `Guid`. A host on MySQL with no MySQL package sets `GuidFormat=None` in its connection string) | The text sorts as `Guid.CompareTo`, so the pages of a query keep the order of D112. EF Core gives each parameter the type of its column, so a parameter of a message id is a fixed ANSI text on SQL Server too. With an `nvarchar` parameter, SQL Server converts the column, and parallel adds of one id got the deadlock 1205 (checked fact after phase 18). |
| A message type, channel, content type, or trace type name, and a trace parent | `varchar(256)` | A longer value gives `FailureTypes.ValidationFailed` with the dialect of SQL Server, PostgreSQL, or MySQL, and `FailureTypes.Unavailable` with no dialect (D178, D322). The library writes a trace parent only in the W3C form, which has 55 characters in its version `00` (D601). |
| An enum value | `varchar(32)` | The name of the value, for example `Pending`. |
| A time | A UTC `DateTime` in the time type of the provider: `datetime2(7)` on SQL Server, text on SQLite, `timestamptz` on PostgreSQL, `datetime(6)` on MySQL | SQL Server and SQLite keep 100 ns. PostgreSQL keeps microseconds, and Npgsql cuts a time down to the microsecond with an integer division, so a time never comes back later than it was. MySQL keeps microseconds too, and the provider cuts a time down to the microsecond before the server can round it up (checked fact of phase 52). The store gives each time the kind UTC on a write and on a read, because a provider can refuse a time with no kind (D319). |
| The claim token and the due time before the claim | `ClaimToken` as `char(36)` (`varchar(36)` on MySQL), and `ClaimedDueAtUtc` | The values of the last claim of a message (section 4.4). |
| The claim count | `ClaimCount` as `int`, required, with no default | The number of the claims of a message that no release gave back (D515). Each add writes the count, so the column has no default (D601). |
| JSON | The option `JsonColumnType`, or else the JSON type of the dialect, or else the text type of the provider: `json` on PostgreSQL, `nvarchar(max)` on SQL Server, `TEXT` on SQLite, `longtext` on MySQL | `Content`, `Trace`, `Tries`, `DisabledChannels`, `Settings`, and `NamedUsers`. The property stays a `string`, and the store keeps its JSON work in C# (D176, D323). |

The collation of each text column comes from the option `TextCollation`, or else from the dialect of a provider package, or else from the database. The SQL Server package gives `Latin1_General_100_BIN2`, the PostgreSQL package gives `C`, and the MySQL package gives `utf8mb4_bin`, so an id or a name is case-sensitive and sorts in ordinal order. The MySQL package sets the character set `utf8mb4` on each table and not on the database, so a migration changes no setting of the database of the host. The default collation of SQLite, `BINARY`, is case-sensitive. A deterministic collation of PostgreSQL is case-sensitive too, but it can sort in another order than the ordinal order. A database with a case-insensitive default, for example SQL Server with `SQL_Latin1_General_CP1_CI_AS`, needs the option or a dialect. A JSON column has no collation, because no query compares or sorts a document, and PostgreSQL refuses a collation on `json` with the error 42804 (checked fact of phase 50).

The JSON type of the column is a choice between the check of each write and the speed (D323):

- PostgreSQL: the dialect gives `json`, which checks each write and keeps the text unchanged. `jsonb` changes the order of the keys and drops duplicate keys, so an event type of a host that needs `$type` as the first key can fail to read. A host selects `jsonb` only with the option.
- SQL Server: the dialect gives no JSON type, so the columns stay `nvarchar(max)`. The type `json` needs SQL Server 2025 or Azure SQL, and a host on such a server selects it with the option.
- MySQL: the dialect gives no JSON type, so the columns are `longtext`. The type `json` sorts the keys and drops duplicate keys, as `jsonb` does, so a host selects it only with the option.
- The stores write a document one time and read it whole, so a text type is faster: `json` parses each write, and `jsonb` also converts each read.

The indexes have the names of the model with no prefix. No index is on `Flags` alone, because a bit test cannot seek in it (D375). The due indexes have no filter, so each provider can use them: `IX_Inbox_Due` on `(Status, NextTryAtUtc, Sequence)` and `IX_Outbox_Due` on `(Channel, Status, NextTryAtUtc, Sequence)` (D104). `Sequence` is the last column, so the index gives the claim order. The other indexes are the indexes of [section 3.1](sqlite.md#31-tables): the unique `(TenantId, Id)` of the inbox and `Id` of the outbox, `Flags`, `(TenantId, CreatedAtUtc, Id)`, `(TenantId, TargetKind, TargetId, CreatedAtUtc)`, and `SourceMessageId`. From phase 64, `IX_Inbox_Purge` and `IX_Outbox_Purge` on `(Status, LastTryAtUtc, CreatedAtUtc)` hold the columns of the purge, so the purge reads no pending row and no content. `IX_Outbox_Pending` on `(Status, Channel, MessageType, Flags, NextTryAtUtc)` holds each column of the pending count of all tenants of the channel page, so the count reads only the index (D385). The purge reads 2 ranges of the purge index for each final status, in the order `Done`, `Failed`, and `Cancelled`: first the rows with a try, `Status = @status AND LastTryAtUtc < @finishedBeforeUtc` in the order of `LastTryAtUtc`, and then the rows with no try, `Status = @status AND LastTryAtUtc IS NULL AND CreatedAtUtc < @finishedBeforeUtc` in the order of `LastTryAtUtc` and `CreatedAtUtc` (D521, D532).

## 4.2 Message format

- `AddAsync` writes the whole message with `MsgHatchJson`. The store takes the event or the envelope, the route trace, and its `$type` out of that document in C#, and writes them into their columns (D143, D318).
- To read a message, the store writes the document from the columns of the row with `Utf8JsonWriter`, and `MsgHatchJson` reads it (D176).
- A JSON column that is not valid JSON goes into the document as a JSON string. So an edited row gives the error of that row only, and an edited column cannot add a property to the document, for example a second `tenant`.

## 4.3 Publish tries

`RecordTryAsync` reads the stored `Sequence`, `TryCount`, and `Tries` of the message, and then writes with one `ExecuteUpdate`:

- With a stored `TryCount` that is not the try number minus 1, the try is already recorded, and the store changes nothing (D27). An id that is not stored gives `FailureTypes.NotFound`.
- Else the store appends the try to the JSON array in C#, and writes the array, the status, `TryCount`, `LastTryAtUtc`, `LastError`, the end of the lease, and the next due time, on the condition of the `Sequence` and the `TryCount` that it read, so the write is one seek of the primary key (D622).
- When another writer changed the row first, the write changes no row, and the store reads the row again.
- Stored tries that a person changed into invalid JSON give `FailureTypes.SerializationFailed`.

The cancel of an outgoing message does the same for each id: it reads the row of the tenant with its `Sequence`, checks in C# that the row is cancellable, appends the try of `PublishTry.Cancel` with the next try number, and writes on the condition of the `Sequence` and the `TryCount` that it read (D110). The condition of the `Sequence` makes the write one seek of the primary key, so the write locks only its row (D621). A write that found its row only through the id, the tenant, the status, and the lease got a plan of cost on SQL Server: a scan of `PK_Outbox` in the order of `Sequence`, or a seek of `IX_Outbox_Created` in the order of `Id`. Neither plan stops after its row. Two parallel cancels with the two plans locked their rows in opposite orders, and SQL Server ended one of them with the deadlock 1205 (checked fact).

The read of the cancel has no filter on the status or the lease (D622). A filter on the status permits a plan through an index that starts with `Status`, for example `IX_Outbox_Purge`. With `READ_COMMITTED_SNAPSHOT` off, which is the default of `CREATE DATABASE`, such a read locks the index entry and then waits for the row, and a write of the row locks the row and then needs the index entry. SQL Server ends one of them with the deadlock 1205 (checked fact).

The cancel of received messages reads the `Sequence` of each id of the list, and then writes all rows with one statement, on the condition of the `Sequence` values, the status, and the lease (D622). So a cancel needs 2 calls for each list, and an error cancels no message. The write reads the primary key, and in each checked plan of SQL Server it locked its rows in the order of `Sequence` (checked fact). So two parallel cancels do not lock rows in opposite orders. SQL Server does not guarantee this order. A write that found its rows through the ids and the tenant got plans with another order, and deadlocked with a parallel cancel (checked fact).

One deadlock stays possible on SQL Server: the claim statement of the dialect locks an entry of the due index and then the row, and a cancel locks the row and then the entry. SQL Server ended the claim in some runs and the cancel in others (checked fact). When the claim is the victim, the dispatch loop waits and claims again, so no message is lost. When the cancel is the victim, it gives a transient error, and the caller can call it again.

## 4.4 Claim pattern

A claim takes the due messages in the order of `NextTryAtUtc`, and then in the order of `Sequence` (D144). It has two forms.

The claim of the base package, with no claim statement, which the MySQL package also uses, because MySQL 8.4 has no `UPDATE ... RETURNING`:

1. A LINQ query reads the `Sequence` of the first due candidates: pending, due at `nowUtc`, in the claim order, at most the count that the claim still needs.
2. One `ExecuteUpdate` claims the candidates that are still pending and due. It sets `ClaimedDueAtUtc` to the due time before the claim, then a new `ClaimToken`, `ClaimCount` plus 1 (D515), and `NextTryAtUtc` and `LeaseUntilUtc` to the end of the lease (D103). The old due time comes first, because some databases, for example MySQL, apply the assignments from left to right.
3. When another dispatcher took a candidate first, the update changes fewer rows, and the store reads the next candidates, until it has the maximum count or no due message is left. So two parallel claims of 5 get 10 different messages.
4. The store reads the claimed rows by the `Sequence` of the candidates and the token, so the token needs no index. This read comes after the update, so each row has the new count.

The claim of a dialect is one statement with the quoted names of the model ([section 4.8](ef-core-providers.md#48-dialect-contract)). On SQL Server:

```sql
UPDATE [msghatch].[Outbox] SET [ClaimedDueAtUtc] = [NextTryAtUtc], [ClaimToken] = @claimToken,
    [NextTryAtUtc] = @leaseUntilUtc, [LeaseUntilUtc] = @leaseUntilUtc,
    [ClaimCount] = [ClaimCount] + 1
OUTPUT inserted.*
WHERE [Sequence] IN (
    SELECT TOP (@maxCount) due.[Sequence] FROM [msghatch].[Outbox] AS due WITH (ROWLOCK, READPAST, UPDLOCK)
    WHERE due.[Status] = @pending AND due.[Channel] = @channel AND due.[NextTryAtUtc] <= @nowUtc
    ORDER BY due.[NextTryAtUtc], due.[Sequence])
```

1. The subquery reads the due index in the claim order, and stops after `maxCount` rows. `UPDLOCK` locks only these rows, and `READPAST` lets a parallel claim skip them. So two parallel claims get different messages.
2. An `UPDATE` of a CTE with the `TOP` puts a sort under the `TOP` as the Halloween protection, because the statement changes the key of the index that it reads. The sort reads and locks each due row, so a parallel claim got only 0 to 3 of 5 rows (checked fact of phase 18).
3. The status is a parameter. SQL Server cannot use a filtered index for a parameter, so a filtered due index made the subquery read each due row, and the parallel claim test failed some runs (checked fact of phase 48). The due index has no filter, and `Status` is a column of it.

On PostgreSQL:

```sql
UPDATE "msghatch"."Outbox" AS claimed SET "ClaimedDueAtUtc" = due."NextTryAtUtc", "ClaimToken" = @claimToken,
    "NextTryAtUtc" = @leaseUntilUtc, "LeaseUntilUtc" = @leaseUntilUtc,
    "ClaimCount" = claimed."ClaimCount" + 1
FROM (
    SELECT "Sequence", "NextTryAtUtc" FROM "msghatch"."Outbox"
    WHERE "Status" = @pending AND "Channel" = @channel AND "NextTryAtUtc" <= @nowUtc
    ORDER BY "NextTryAtUtc", "Sequence"
    LIMIT @maxCount
    FOR UPDATE SKIP LOCKED) AS due
WHERE claimed."Sequence" = due."Sequence"
RETURNING claimed.*
```

1. The subquery reads the due rows in the claim order, stops after `maxCount` rows, and locks them. `SKIP LOCKED` lets a parallel claim skip the locked rows and take the next due rows.
2. The subquery gives the due time before the claim to `ClaimedDueAtUtc`, and `RETURNING` gives each column of each claimed row after the claim. `FromSqlRaw` runs the statement with no composition.
3. When a parallel writer changed a locked candidate first, PostgreSQL checks the condition again on the new row, and the claim takes fewer rows.

After each form:

- The store sorts the claimed rows by `ClaimedDueAtUtc` and `Sequence`. The end of the lease is the next due time of a claimed message (D103).
- Each claimed row has `ClaimCount` after the add of 1: `OUTPUT inserted.*` on SQL Server, `RETURNING claimed.*` on PostgreSQL, and the second read of the base claim give the values after the update (D515).
- A claimed row that the code cannot read stays out of the result. A transient error keeps the row leased for a newer instance. A permanent error sets the status `Failed`, ends the lease, and writes `{ErrorName}: {message}` into `LastError`.
- When the claim takes fewer than `maxCount` rows, a query reads `MIN(NextTryAtUtc)` of the pending rows as `NextDueAtUtc`. Else `NextDueAtUtc` is now.

A release (D457, D462) runs one `ExecuteUpdate` for each group of messages with the same lease end, and for the inbox also the same tenant, on one store context. It sets `NextTryAtUtc` to `nowUtc` and `LeaseUntilUtc` to null, and subtracts 1 from `ClaimCount` (D515). Its filter has the lease end, the tenant of the inbox, and `ids.Contains(row.Id)`. A message with no lease end gives no update, because a filter on a null lease end matches a message that no claim has. The count is the sum of the changed rows.

The outbox claim first reads the latest state row of its channel. With a down row, it claims nothing, and returns the down state as `ClaimResult.Down` (D106). A state row is an EF Core insert on the key `(Channel, Version)`. When another caller added the version first, the insert fails on the key, the store reads that the version is stored, and gives false, so `ChannelState.ChangeAsync` reads the latest row again (D277). `TryStartChannelCheckAsync` reads the latest version, and then runs one `ExecuteUpdate` of that version with the condition `NextCheckAtUtc <= @now`, as the MongoDB store does. One statement with a subquery of the latest version does not run on MySQL, which refuses a subquery on the table of an `UPDATE` with the error 1093 (checked fact of phase 52).

## 4.5 Two parts and the tenant field

- `EntityFrameworkInboxStore` and `EntityFrameworkOutboxStore` are the dispatch stores. `For(key)` gives the tenant store of a key. `EntityFrameworkInboxStore.For(key, context)` gives the tenant store of the inbox in the transaction of the host (section 4.11).
- `AddAsync` of the inbox is an EF Core insert on the unique key `(TenantId, Id)`. When the insert fails and the key is stored, for example from a parallel caller, the store treats the add as done. Each other failed insert gives `FailureTypes.Unavailable`.
- `AddAsync` of the outbox adds a batch in one transaction, inside the execution strategy of the provider, one row after the other, so `Sequence` keeps the order of the batch. The batch first drops a second message with the same id. When a row has a stored id, the store rolls back, reads the stored ids, and adds the other rows in a new transaction, because some databases, for example PostgreSQL, end a transaction after an error.
- The other operations are LINQ: a query page with `OrderByDescending` and `Take`, a count with `GroupBy`, a retry and the cancel of a received message with `ExecuteUpdateAsync`, and a purge with `OrderBy`, `Take`, and `ExecuteDeleteAsync` for each range of section 4.1. An `ExecuteUpdate` sets a column only after each assignment that reads it, because MySQL applies the assignments from left to right: a retry first sets the new try limit and the claim count from the old status, and then the status (checked fact of phase 52). The retry sets `ClaimCount` to `TryCount` for a failed row, and keeps it for a pending row (D515). A query reads only the columns of a summary.

## 4.10 Connections, versioning, and limits

- Each operation makes its own context through the pooled `IDbContextFactory` of its context, so the stores are thread-safe singletons (D130).
- A provider that is not relational fails the startup validation of `UseEntityFrameworkStores` and of `UseEntityFrameworkSubscriptionStore` with an `OptionsValidationException` that names the setup method and the provider, and each store call gives `FailureTypes.NotFound` (D175, D182).
- A store classifies an exception in the order of D141 and D322:
  1. A cancelled token gives `FailureTypes.OperationCancelled`.
  2. The classifiers of the host, `IExceptionClassifier<TContext>` with the context of the store as the client, in the order of their registration. `IExceptionClassifier<MsgHatchDbContext>` serves the inbox, the outbox, and the registry settings, and `IExceptionClassifier<MsgHatchSubscriptionDbContext>` serves the subscription store. A host adds one with `AddExceptionClassifier<MsgHatchDbContext, TClassifier>()`.
  3. `FailureTypeOf` of the dialect. The SQL Server dialect gives `FailureTypes.Rejected` for the numbers 229, 230, 262, and 18456, a missing permission or a failed login, and `FailureTypes.ValidationFailed` for 207, 208, 2628, and 8152, a missing column or table and a value that is too long. The PostgreSQL dialect gives `FailureTypes.Rejected` for the states `42501`, `28000`, and `28P01`, and `FailureTypes.ValidationFailed` for `42P01`, `42703`, and `22001`. The MySQL dialect gives `FailureTypes.Rejected` for the numbers 1044, 1045, 1142, and 1143, and `FailureTypes.ValidationFailed` for 1054, 1146, and 1406. So these errors are not transient.
  4. The built-in mapping: each other database failure gives `FailureTypes.Unavailable`, and a stored value that a person changed into an invalid value gives `FailureTypes.SerializationFailed`.
- The message of each such error is the name of the caught exception type and the code that `ErrorCodeOf` of the dialect gives for the database exception inside it, or its SQLSTATE with no dialect, for example `DbUpdateException (2627)` (D490, [section 1.6](rules.md#16-time-errors-and-test-data)).
- The base package references only `Microsoft.EntityFrameworkCore.Relational`, so the host adds the provider. The SQL Server package references `Microsoft.EntityFrameworkCore.SqlServer`. With version 10.0.15, it brings `Microsoft.Data.SqlClient` 6.1.7 and `System.Security.Cryptography.Pkcs` 10.0.13, which has no advisory (checked fact of phase 48). The PostgreSQL package references `Npgsql.EntityFrameworkCore.PostgreSQL`, 10.0.4 with Npgsql 10.0.4 in phase 49. The MySQL package references `Microting.EntityFrameworkCore.MySql`, 10.0.14 with `MySqlConnector` 2.6.2 in phase 52 (D325).
- The tests run the contract bases on SQLite (unit tests), on SQL Server with no dialect and the binary collation of the option, on SQL Server with the dialect on a database of the migrations, on PostgreSQL with no dialect and the collation of the database, on PostgreSQL with the dialect on a database of the migrations, on MySQL with no dialect and the binary collation of the option, and on MySQL with the dialect on a database of the migrations. The contract bases also run with the option `JsonColumnType`: `jsonb` on PostgreSQL, and `json` on SQL Server 2025 (D323). The integration tests run on SQL Server 2025 CU7, on PostgreSQL 18.7, and on MySQL 8.4.13: on the servers of `appsettings.Local.json`, for example the local containers dev-mssql, dev-postgres, and dev-mysql, or else in containers through Testcontainers (D180).
- PostgreSQL allows 100 connections by default, and Npgsql keeps a pool of up to 100 connections for each connection string. The test fixture gives each test database a pool of at most 10 connections. With the default pool, the parallel tests failed with the error 53300, "too many clients already" (checked fact of phase 49). Npgsql also keeps an idle connection for 300 seconds by default, which is longer than a run. So the server kept each connection of each test that ended until the end of the run, up to 83 client connections, and the dispatch signal tests at the end of a run sometimes failed with the error 53300. The pools of the test fixture close a connection after 1 second with no use, and a run then kept at most 29 client connections (checked fact of phase 64). The drop of a test database waits for a checkpoint of the server. On a local container, a checkpoint at that time took 36 seconds to sync its files, more than the default command timeout of 30 seconds of Npgsql. So the drop of the test fixture has a command timeout of 300 seconds (checked fact of phase 64). A host with many connection strings on one server sets `Maximum Pool Size` in the same way. MySQL allows 151 connections by default, so the MySQL test fixture also gives each test database a pool of at most 10 connections.
- The name of a MySQL test database starts with the prefix of D180 with no `_data_efcore`, for example `msghatch_subscriptions_mysql__`, because the migration lock allows at most 45 characters in the name of a database ([section 4.9](ef-core-providers.md#49-schema-migrations)).
- A reset of a MySQL test database empties each table that has a row with `TRUNCATE TABLE`. After a `DELETE`, InnoDB keeps a deleted key as a delete-marked record, and two parallel inserts of that key took shared gap locks and deadlocked with the error 1213 (checked fact of phase 52). A store never deletes a channel state row. In a host, the deadlock can come only from two parallel inserts of a key that a delete removed, and it gives the transient `FailureTypes.Unavailable`.
- The schema and the collation are a part of the options of each context. So two hosts with two schemas in one process get two models.
- One delete statement of a purge deletes at most 1,000 rows, and commits alone. A range repeats its statement until a statement deletes fewer rows than its count, and the purge ends at `maxCount` or after the last range. An error of a statement is the result of the purge, the rows of the statements before stay deleted, and the caller repeats the purge. SQL Server changes the row locks of one statement to a table lock at about 5,000 locks of one index, and 1,000 rows stay below that (D521).
- The plans of the 6 delete statements of a purge, with 10,000 finished rows and current statistics (checked facts of phase 80). The statement of SQL Server and of PostgreSQL deletes the rows of an `IN` subquery with `TOP(@p)` or `LIMIT @p`, and the statement of MySQL is one `DELETE` with `ORDER BY` and `LIMIT`:
  - MySQL 8.4.13: each statement is a range of the purge index, with no filesort. With `ORDER BY CreatedAtUtc` only, a range with no try has a filesort, because MySQL sees no constant in `IS NULL` (D532). The old statement with `COALESCE` had a filesort of a full scan.
  - SQL Server 2025: each subquery is `Top` over an `Index Seek` of the purge index, with no sort, also with `ORDER BY CreatedAtUtc` only. For the outbox at 10,000 rows, the `IN` join reads the table with a `Hash Match` and an `Index Scan` of `IX_Outbox_Created`. At 1 million rows, the join is `Nested Loops` with a `Clustered Index Seek` of the key, and the plan has no scan. The `Sort` operators of that plan sort the deleted rows for the `Index Delete` of each other index, and do not sort the range.
  - PostgreSQL 18.7: the planner reads a table of 10,000 rows with a bitmap scan of `IX_Outbox_Pending`, a `Sort`, and a `Seq Scan` of the `IN` join. At 100,000 rows, a range with a try reads `Index Scan` of the purge index with no sort, and the join still has a `Seq Scan`. At 1 million rows, each statement is `ModifyTable` > `Nested Loop` > `Aggregate` > `Subquery Scan` > `Limit` > `Index Scan` of the purge index > `Index Scan PK_Outbox`, with no sort and no sequential scan, also for a range with no try. With no sort, no sequential scan, and no bitmap scan, each subquery is an `Index Scan` of the purge index with no sort. With `ORDER BY CreatedAtUtc` only, the plan of a range with no try fails this rule (D532, D533).

## 4.11 The inbox in the transaction of the host

An app with its own `DbContext` adds an event to the inbox in the transaction of that context, which is the transactional outbox pattern (D331 to D333).

- The app maps the inbox in `OnModelCreating` of its context with `modelBuilder.MapMsgHatchInbox(this)`. The entity type has the table, the columns, the key, and the indexes of the inbox of `MsgHatchDbContext`, because both contexts map it with the same code. The table is excluded from the migrations of the app, so the migrations of the provider packages own it, and `MigrateMsgHatchAsync` creates it (D320).
- The schema or the prefix, the UTC kind of the times, the collation, and the JSON type go on the inbox entity type only, so the other tables and the conventions of the app do not change. Each column of the inbox has an explicit name, so a naming convention of the app does not rename it. `CustomizeEntity` of the dialect changes the inbox for its provider: on MySQL, a text of a fixed length is `varchar`. The character set of MySQL stays out of the inbox of the app, because only a migration uses it.
- The generic setup method, for example `UseEntityFrameworkPostgreSqlStores<AppDbContext>(connectionString)`, registers the stores and their own contexts as the method with no type parameter does. With `ConfigureDbContext`, it gives the context of the app the MsgHatch options and the dialect of the store contexts, and the interceptor of the wake.
- The inbox tenant store is scoped (D332). Its `AddAsync` adds the row to the scoped context of the app, and does not save. The `SaveChangesAsync` of the app writes the inbox row with the rows of the app, in the transaction of the app or in the transaction of the save. With no save, nothing is stored. An id that is stored fails the save with the `DbUpdateException` of EF Core, on the unique key `(TenantId, Id)`, so the rows of the app are not stored a second time either. A second add of an id that the context tracks adds nothing more. Each other member of the tenant store, and the inbox loop, use the store contexts.
- The interceptor wakes the inbox loop (D333). After a save that wrote an inbox row, it notifies `DispatchTopic.Inbox`: after the save with no transaction of the app, or else after the commit of that transaction. A failed save, a rollback, or a save with no inbox row notifies nothing. It reads the added inbox rows with no detection of changes. A notify error logs the Warning 2700. A commit of the `DbTransaction` outside EF Core, or an ambient transaction, gets no wake after the commit, so the loop finds the row at its next poll. The notify of the pipeline after the add stays, and costs at most one empty claim.
- The startup validation fails when the context of the app is not a scoped service, when its provider is not relational, when its model has no inbox, and when it uses another server or database than the store contexts. The check compares `DataSource` and `Database` of the two connections, and opens no connection.
- The base package has the same generic method, `UseEntityFrameworkStores<TContext>(configure)`, for a provider with no provider package. The context of the app gets the dialect of `configure`.

## 4.12 Dispatch signal on PostgreSQL

`UsePostgreSqlDispatchSignal()` of the PostgreSQL package selects `PostgreSqlDispatchSignal`, which wakes the dispatch loops of each host that uses the same database, also on another machine (D334). Section 4.9 of the design describes it. From phase 64, `UsePostgreSqlDispatchSignal(dataSource)` takes an `NpgsqlDataSource` of the host instead of the connection string of the stores (D385).

- One connection of the signal runs `LISTEN msghatch_dispatch`. `NotifyAsync` runs `pg_notify` on the same channel in the background, with the payload `{sender}:{topic}`. The channel name is fixed, as the collection `msghatch_signals` of MongoDB is. So two MsgHatch systems in one database wake each other, which costs one empty claim.
- The signal needs no table, no trigger, and no migration. With the inbox in the transaction of the app, the interceptor of section 4.11 notifies after the commit of the app.
- The signal has no options. It uses the connection string of the PostgreSQL store contexts, so the startup validation fails when the EF Core stores are not on PostgreSQL.
- The listening connection needs a session of its own on the server. A pooler in transaction mode, for example PgBouncer, does not support `LISTEN`. The connection has no multiplexing. It has the `Keepalive` of the connection string, or else 30 seconds, so a firewall that drops idle connections keeps it open. It has the `Timeout` of the connection string, or else 5 seconds, so a stop of the host waits at most that time for a connect that the server does not answer (D461).
