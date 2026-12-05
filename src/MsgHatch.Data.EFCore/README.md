# MsgHatch.Data.EFCore

The EF Core stores of [MsgHatch](https://github.com/biliktamas79/MsgHatch), on each relational EF Core provider. The package implements `IInboxStore`, `IOutboxStore`, `IRegistrySettingsStore`, and `ITenantRegistryStore` of `MsgHatch.Domain` on the tables of `MsgHatchDbContext`, through a pooled `IDbContextFactory`. It has no SQL text and no provider name: the claim, the adds, and the writes of the publish tries are LINQ queries and EF Core writes.

For SQL Server, use the package `MsgHatch.Data.EFCore.SqlServer`. It adds the claim with `READPAST`, the binary collation, the schema migrations, and a setup with one call. For PostgreSQL, use the package `MsgHatch.Data.EFCore.PostgreSql`, with the claim with `SKIP LOCKED` and the collation `C`. For MySQL, use the package `MsgHatch.Data.EFCore.MySql`, with the collation `utf8mb4_bin` and the tables with the prefix `MsgHatch`. For another provider, add the EF Core provider and the migrations of the host.

## Install

```shell
dotnet add package MsgHatch.Data.EFCore
dotnet add package Microsoft.EntityFrameworkCore.Sqlite
```

For SQL Server:

```shell
dotnet add package MsgHatch.Data.EFCore.SqlServer
```

For PostgreSQL:

```shell
dotnet add package MsgHatch.Data.EFCore.PostgreSql
```

For MySQL:

```shell
dotnet add package MsgHatch.Data.EFCore.MySql
```

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseEntityFrameworkStores(o => o.UseSqlite(connectionString));
```

The first argument sets the provider and the connection of the contexts. The startup validation fails for a provider that is not relational. `UseEntityFrameworkStores` binds `EntityFrameworkStoreOptions` from the section `EntityFramework` under the root of `AddMsgHatch`, by default `MsgHatch:EntityFramework`, and validates them at the start of the host. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseEntityFrameworkStores(
        o => o.UseSqlite(connectionString),
        o => o.Schema = "messaging");
```

With the SQL Server package, one call selects the stores, the dialect of SQL Server, and the migrations of the package:

[//]: # (snippet: setup-sqlserver)
```csharp
services.AddMsgHatch()
    .UseEntityFrameworkSqlServerStores(connectionString);
```

The PostgreSQL package does the same with the dialect of PostgreSQL. Each time is a `timestamptz` there, which keeps microseconds, so a time comes back cut down to the microsecond:

[//]: # (snippet: setup-postgresql)
```csharp
services.AddMsgHatch()
    .UseEntityFrameworkPostgreSqlStores(connectionString);
```

The MySQL package does the same with the dialect of MySQL. A schema of MySQL is a database, so the tables have the prefix `MsgHatch` in the database of the connection, for example `MsgHatchOutbox`. Each time is a `datetime(6)` there, which keeps microseconds:

[//]: # (snippet: setup-mysql)
```csharp
services.AddMsgHatch()
    .UseEntityFrameworkMySqlStores(connectionString);
```

## Inbox in the transaction of the host

An app with its own `DbContext` can add an event to the inbox in the transaction of that context, which is the transactional outbox pattern (D331). The app maps the inbox table in `OnModelCreating` of its context:

[//]: # (snippet: host-model)
```csharp
modelBuilder.MapMsgHatchInbox(this);
```

Then it registers its context as a scoped service, and selects the stores with the type of the context, on the same database. Here `TestHostContext` is the context of the app:

[//]: # (snippet: host-setup)
```csharp
services.AddDbContext<TestHostContext>(o => o.UseSqlite(connectionString));
services.AddMsgHatch()
    .UseEntityFrameworkStores<TestHostContext>(o => o.UseSqlite(connectionString));
```

`AcceptAsync` then adds the inbox row to the scoped context of the app, and does not save. The `SaveChangesAsync` of the app writes the inbox row with the rows of the app in one transaction (D332):

[//]: # (snippet: host-accept)
```csharp
db.Orders.Add(order);
await notifications.AcceptAsync(new TestEvent("order 1001"), new MessageContext(eventId), ct);
await db.SaveChangesAsync(ct);
```

With no save, nothing is stored. An event id that is stored fails the save with the `DbUpdateException` of EF Core, so the rows of the app are not stored a second time. A second `AcceptAsync` of the same id in one scope adds nothing more. An interceptor on the context of the app wakes the inbox loop after the commit of a save with an inbox row, or after the save with no transaction of the app (D333). A commit of the `DbTransaction` outside EF Core gets no wake, so the loop finds the row at its next poll. The inbox loop and each other store use the store contexts. The context of the app gets the schema, the collation, the JSON type, and the dialect of the store contexts. The migrations of the app never contain the inbox table, so `MigrateMsgHatchAsync` still creates it. The startup validation fails when the context is not a scoped service, when its provider is not relational, when its model has no inbox, and when it uses another database than the store contexts. An app with no `DbContext` of its own keeps `UseEntityFrameworkStores` with no type parameter. Each provider package has the same generic setup method, for example `UseEntityFrameworkPostgreSqlStores<TContext>`.

## Claim

A claim takes the due messages in the order of their due time, and then in the order of their add. The store reads the due candidates with a LINQ query, and claims those that are still pending and due with one `ExecuteUpdate` and a new claim token. When another dispatcher took a candidate first, the store reads the next candidates, until it has the maximum count or no due message is left.

## Collation

An id of a tenant, a company, or a user is case-sensitive, so `t1` and `T1` are two tenants. Use a case-sensitive collation of the text columns: the option `TextCollation` sets it, or else the dialect of a provider package, or else the database. The default collation of SQLite, `BINARY`, is case-sensitive.

## JSON columns

The columns `Content`, `Trace`, `Tries`, and `DisabledChannels` hold JSON documents. Their type comes from the option `JsonColumnType`, or else from the dialect of a provider package, or else it is the text type of the provider. The PostgreSQL package gives `json`, which checks each write. The SQL Server package keeps `nvarchar(max)`, because the type `json` needs SQL Server 2025 or Azure SQL. The stores keep the JSON work in C#, and a JSON column has no collation, because no query compares or sorts a document.

## Errors

A store gives each failure as an `Error` value. It classifies an exception in this order, and the first result that is not null wins:

1. A cancelled token gives `Errors.OperationCancelled`.
2. The exception classifiers of the host, in the order of their registration.
3. The dialect of the provider package. The SQL Server and PostgreSQL packages give `Errors.Rejected` for a missing permission or a failed login, and `Errors.ValidationFailed` for a missing table or column and for a value that is too long.
4. The built-in mapping: `Errors.Unavailable` for each other database failure, and `Errors.SerializationFailed` for a stored value that a person changed into an invalid value.

The client of a classifier is the context of the stores, so `IExceptionClassifier<MsgHatchDbContext>` serves the inbox, the outbox, and the registry settings. A type that is not transient stops the retries of the message. For example, a classifier that rejects a write to a read-only SQLite file:

[//]: # (snippet: classifier)
```csharp
services.AddMsgHatch()
    .UseEntityFrameworkStores(o => o.UseSqlite(connectionString))
    .AddExceptionClassifier<MsgHatchDbContext, SqliteReadOnlyClassifier>();
```

[//]: # (snippet: classifier-type)
```csharp
public sealed class SqliteReadOnlyClassifier : IExceptionClassifier<MsgHatchDbContext>
{
    private const int _readOnly = 8;

    public ErrorType? Classify(Exception exception) =>
        exception.GetBaseException() is SqliteException { SqliteErrorCode: _readOnly } ? Errors.Rejected : null;
}
```

## Schema migrations

Only `MigrateMsgHatchAsync` changes the schema. It applies the migrations of each registered MsgHatch context, `MsgHatchDbContext` and the subscription context. Each context has a history table of its own in the schema of the options, `__StoreMigrations` and `__SubscriptionMigrations`, so the migration history of the host does not change. On a database with no schemas, the history tables are `__MsgHatchStoreMigrations` and `__MsgHatchSubscriptionMigrations`. EF Core locks the database during the migration, so two hosts that start at the same time apply each migration one time.

[//]: # (snippet: migrate)
```csharp
await serviceProvider.MigrateMsgHatchAsync(ct: cancellationToken);
```

- A host calls the method at its start. Where only the pipeline has the rights to change the schema, a separate console app of the pipeline calls it, and the service gets only the rights to read and write rows. The example `examples/SchemaMigrator` is such a console app.
- An optional action gives the migration its own provider setup on top of the setup of the stores, for example `o => o.UseSqlServer(migrationConnectionString)`. With no action, the migration uses the setup of the stores. MsgHatch never logs a connection string.
- `ScriptMsgHatchMigrations` gives an idempotent SQL script of the migrations, for a pipeline or a database administrator that runs only SQL.
- With the option `RequireCurrentSchema`, which is true by default, the start of the host fails when a migration is not applied. A host calls `MigrateMsgHatchAsync` before the start of the host. A tool that only applies the migrations sets the option to false. The message names the context and the migration. The check reads only the history tables.
- A provider package ships the migrations of its context. For a provider with no MsgHatch package, the host generates the migrations of the MsgHatch contexts in its own assembly, for example `o => o.UseSqlite(connectionString, sqlite => sqlite.MigrationsAssembly("MyHost"))` and `dotnet ef migrations add InitialMsgHatch --context MsgHatchDbContext`. `MigrateMsgHatchAsync` applies them.

## Provider packages

A provider package implements `IEntityFrameworkStoreDialect` of the namespace `MsgHatch.Data.EFCore.Providers`: the name of the EF Core provider that it serves, the default collation, the error type of a database exception, and an optional claim statement. Its migrations derive from `EntityFrameworkStoreMigration` and `EntityFrameworkStoreModelSnapshot` of the namespace `MsgHatch.Data.EFCore.Migrations`, so each migration takes the schema and the collation of the options at run time. The package gives the dialect to the contexts with `UseEntityFrameworkStoreDialect`. The base package gives the claim statement the quoted names of the table, the columns, and the parameters in `ClaimStatementNames`, and runs it with `FromSqlRaw`. The startup validation fails when the dialect serves another provider than the provider of the context. With `CustomizeEntity`, a dialect changes the inbox table in a context of the host for its provider, for example the type of a column. The default does nothing.

A database with no schemas inside it, for example MySQL, where a schema is a database, has a dialect with `HasSchemas` false. Then each table and each history table gets the prefix `MsgHatch` and no schema, for example `MsgHatchOutbox` and `__MsgHatchStoreMigrations`, in the database of the connection. The names of the indexes do not change. The option `Schema` then has no effect, so the startup validation fails when it is not the default `msghatch`.

## Options

[//]: # (options: EntityFrameworkStoreOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Schema` | `string` | `msghatch` | Required. The database schema of the tables. It starts with an ASCII letter or `_`, and contains only ASCII letters, digits, and `_`. Only the default with the dialect of a database with no schemas. |
| `TextCollation` | `string?` | the collation of the dialect, or else of the database | The collation of each text column, so of each id and name, for example `Latin1_General_100_BIN2`. Only ASCII letters, digits, `_`, `.`, and `-`. |
| `JsonColumnType` | `string?` | the JSON type of the dialect, or else the text type of the provider | The type of each JSON column, for example `json`, `jsonb`, or `nvarchar(max)`. It starts with an ASCII letter, contains only ASCII letters, digits, and `_`, and can end with a size in parentheses. |
| `RequireCurrentSchema` | `bool` | `true` | The start of the host fails when a migration of a MsgHatch context is not applied. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "EntityFramework": {
      "Schema": "msghatch",
      "RequireCurrentSchema": true
    }
  }
}
```

## Health check

The inbox store and the outbox store implement `CheckHealthAsync` of their dispatch store (D441). It runs a query of no row on its table on each provider, so a missing table gives an error. The check changes no message. `WithInboxStoreHealthCheck` and `WithOutboxStoreHealthCheck` of `MsgHatch.Domain` call it, and a successful claim of a dispatch loop within `TrafficWindow` saves the call (D434).

## Version history

### 0.24.2 (2026-12-05)

- An exception of the notify after the save or the commit of the host no longer leaves the save or the commit, and gives the event 2700 with the exception (D469). Before, it left `SaveChangesAsync` or the commit after the database held the change, and after a sync save or commit it ended as an unobserved task exception with no log.

### 0.24.0 (2026-12-05)

- The inbox store and the outbox store implement `ReleaseAsync`: they release a claimed message that the same claim still has (D457), with no change of the stored format or the schema. One `ExecuteUpdate` releases the messages of one lease end, and for the inbox of one tenant (D462).

### 0.22.0 (2026-12-05)

- The inbox store and the outbox store implement `CheckHealthAsync` with a read of the storage that changes no message (D441).

### 0.19.0 (2026-12-04)

- `UseEntityFrameworkStores`, `MigrateMsgHatchAsync`, `ScriptMsgHatchMigrations`, `MapMsgHatchInbox`, and `UseEntityFrameworkStoreDialect` have `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because EF Core is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.

### 0.18.0 (2026-12-04)

- Each publish try in the JSON column `Tries` has `providerResponse`, the text of the reply of the provider for a success, or null (D409). A try of an earlier version with no `providerResponse` reads as null. The column does not change, so the provider packages need no migration.

### 0.17.0 (2026-12-04)

- `UseEntityFrameworkStores` registers `EntityFrameworkTenantRegistryStore`, the tenant registry of D391, on the table `TenantEntry`, `MsgHatchTenantEntry` on MySQL. The key `Tenant` has at most 256 characters and the collation of the options, and a lookup reads one row by the key. With `UseStoredTenants` of `MsgHatch.Domain`, the tenants of the table are the tenant source. A host with its own migrations of `MsgHatchDbContext` adds a migration for the new table.

### 0.16.1 (2026-12-03)

- The batch add of the outbox detaches each row after its save, so each save detects the changes of one row (E-2). A batch of 3,000 messages on SQLite takes about 0.8 s, and no longer about 5 s.
- A cancel of the token gives `Errors.OperationCancelled` also when the provider reports it as a database exception, as SqlClient does with the number 0 (E-4). So the stop of a host no longer gives store failures.
- A timeout of the connection pool, an `InvalidOperationException` with no inner exception, gives `Errors.Unavailable` (E-5). Before, the exception left the store.
- The add of a received message to the context of the host gives `Errors.NotFound` for a model with no inbox, and no longer throws (E-16). It runs no `DetectChanges` of the change tracker of the host.
- A read of a row checks its JSON texts with a `Utf8JsonReader`, and builds no `JsonDocument` (E-13).
- The summary of `MsgHatchDbContext` tells that a provider package ships the migrations of the context, and that `MigrateMsgHatchAsync` applies them (E-10).
- An `InvalidOperationException` of the execution strategy of a provider with a `DbUpdateException` inside, as Npgsql gives for a serialization failure in a save, gives `Errors.Unavailable`. Before, the exception left the store.

### 0.16.0 (2026-12-02)

- The inbox store completes or fails a received message only when its stored lease end equals the lease end of the claimed message, and else gives `Errors.Conflict` (D373). So a late result after a lost lease no longer changes the message of a second claim.
- Breaking: `ScriptMsgHatchMigrations` is synchronous and takes no token, in place of `ScriptMsgHatchMigrationsAsync`, and `MigrateMsgHatchAsync` returns `ValueTask` (D379).
- Breaking: `EntityFrameworkStoreOptionsValidator` is internal, because only the setup methods build it (D380). The setup validates the options at the start, as before.
- The model has the new indexes `IX_Inbox_Purge` and `IX_Outbox_Purge` for the purge, and `IX_Outbox_Pending` for the pending count of all tenants (D385). A host with migrations of its own, or with the inbox in its context through `MapMsgHatchInbox`, adds a migration.
- Breaking: `RequireCurrentSchema` is true by default, so the start of a host whose schema is behind fails, with the names of the context and the migration (D385). A tool that applies the migrations sets it to false.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.
- Breaking: The column `Flags` of the inbox and the outbox is a 64-bit integer, and a query finds a test message by its bit (D375). A bit test cannot seek in an index, so the model has no index on `Flags` alone. The migration `FlagsAsNumber` of each provider package changes the column, and drops the indexes `IX_Inbox_Flags` and `IX_Outbox_Flags`. A host with migrations of its own adds a migration that does the same, and turns the text `Test` into 1 and each other text into 0.

### 0.9.0 (2026-11-26)

- `UseEntityFrameworkStores<TContext>` selects the stores with the inbox in the transaction of the context `TContext` of the host (D331, D332). `AcceptAsync` adds the inbox row to the scoped context, and the save of the host writes it. The startup validation checks the context. `EntityFrameworkInboxStore.For(TenantKey, DbContext)` gives the tenant store of this mode.
- The generic setup method adds an interceptor to the context of the host, which wakes the inbox loop after the commit of a save with an inbox row (D333). A notify error logs the Warning 2700.
- `MapMsgHatchInbox`, an extension method of `ModelBuilder`, maps the inbox table of the stores in a context of the host, with the table, the columns, the key, and the indexes of `MsgHatchDbContext` (D331). The migrations of the host never contain the table, and the other tables and the conventions of the host do not change.
- `IEntityFrameworkStoreDialect` has the default method `CustomizeEntity`, which changes the inbox table in a context of the host for one provider. The default does nothing, so a dialect of a host still compiles.

### 0.8.0 (2026-11-26)

- Breaking: the constant `EntityFrameworkStoreOptions.SectionName` is removed. `EntityFrameworkStoreOptions.SectionKey` is `EntityFramework`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:EntityFramework`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.7.0 (2026-11-25)

- The new package `MsgHatch.Data.EFCore.MySql` ships the dialect and the migrations for MySQL.
- `IEntityFrameworkStoreDialect` gets the default property `HasSchemas`, which gives true. With false, each table and each history table gets the prefix `MsgHatch` and no schema, for example `MsgHatchOutbox` and `__MsgHatchStoreMigrations`, and the startup validation fails when the option `Schema` is not the default `msghatch`.
- A retry of a failed message and the start of a channel check also work on MySQL. The retry sets the new try limit before the status, because MySQL applies the assignments of an `UPDATE` from left to right. The channel check reads the latest version first, because MySQL refuses a subquery on the table of an `UPDATE` (error 1093).

### 0.5.0 (2026-11-24)

- Breaking: the JSON columns get the type of the new option `JsonColumnType`, or else the new default property `JsonColumnType` of `IEntityFrameworkStoreDialect`, or else the text type of the provider. A JSON column has no collation. `EntityFrameworkStoreMigration` and `EntityFrameworkStoreModelSnapshot` get the property `JsonColumnType`, which a migration of a provider package uses in place of the type of the design time.
- Breaking: `IEntityFrameworkStoreDialect` gets the default method `ErrorTypeOf`. The stores ask the classifiers `IExceptionClassifier<MsgHatchDbContext>` of the host, then the dialect, and then the built-in mapping. The constructors of the stores get the optional parameter `classifiers`, and the setup method gives them the registered classifiers.
- Breaking: the tables, the indexes, and the history table drop the prefix `MsgHatch`, because the schema of the options keeps them apart from the tables of the host: `Inbox`, `Outbox`, `ChannelState`, `ChannelEntry`, `MessageTypeEntry`, `IX_Outbox_Due`, and `__StoreMigrations`. The SQLite and MongoDB stores keep the prefix. A host with migrations of its own makes them again.
- Breaking: the API of a provider package moves into its own namespaces. `IEntityFrameworkStoreDialect`, `EntityFrameworkStoreDialectExtensions`, and `ClaimStatementNames` are in `MsgHatch.Data.EFCore.Providers`, and `EntityFrameworkStoreMigration` and `EntityFrameworkStoreModelSnapshot` are in `MsgHatch.Data.EFCore.Migrations`. A host that uses only the stores, the options, and `MsgHatchDbContext` needs no change.

### 0.4.0 (2026-11-24)

- The new package `MsgHatch.Data.EFCore.PostgreSql` ships the dialect and the migrations for PostgreSQL. This package does not change.

### 0.3.0 (2026-11-24)

- Breaking: the schema changes. Each message table gets the columns `ClaimToken` and `ClaimedDueAtUtc`. The due indexes have no filter: `IX_MsgHatchInbox_Due` is on `(Status, NextTryAtUtc, Sequence)`, and `IX_MsgHatchOutbox_Due` is on `(Channel, Status, NextTryAtUtc, Sequence)`. A host with its own migrations adds a migration of `MsgHatchDbContext`.
- Breaking: the package no longer gives the text columns the collation `Latin1_General_100_BIN2` on SQL Server. The collation comes from the new option `TextCollation`, or else from the dialect of a provider package, or else from the database.
- The stores run on each relational EF Core provider, for example SQLite. The claim, the adds, and the writes of the publish tries have no SQL text. The startup validation fails only for a provider that is not relational.
- The contract `IEntityFrameworkStoreDialect` of a provider package, with `ClaimStatementNames` and `UseEntityFrameworkStoreDialect`. The startup validation fails for a dialect of another provider.
- Each time gets the kind UTC also on a write, because a provider can refuse a time with no kind.
- The migration step: `MigrateMsgHatchAsync`, `ScriptMsgHatchMigrationsAsync`, the option `RequireCurrentSchema`, and the history table `__MsgHatchMigrations`. The new package `MsgHatch.Data.EFCore.SqlServer` ships the migrations for SQL Server.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.EntityFrameworkCore.Relational` within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the EF Core inbox, outbox, and registry settings stores with `UseEntityFrameworkStores`, with SQL Server as the provider.
