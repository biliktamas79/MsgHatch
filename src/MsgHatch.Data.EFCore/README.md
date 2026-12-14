# MsgHatch.Data.EFCore

The EF Core stores of [MsgHatch](https://github.com/biliktamas79/MsgHatch), on each relational EF Core provider. The package implements `IInboxStore`, `IOutboxStore`, `IRegistrySettingsStore`, and `ITenantRegistryStore` of `MsgHatch` on the tables of `MsgHatchDbContext`, through a pooled `IDbContextFactory`. It has no SQL text and no provider name: the claim, the adds, and the writes of the publish tries are LINQ queries and EF Core writes.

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

## Quick start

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

An app with its own `DbContext` can add an event to the inbox in the transaction of that context, which is the transactional outbox pattern. The app maps the inbox table in `OnModelCreating` of its context:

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

`AcceptAsync` then adds the inbox row to the scoped context of the app, and does not save. The `SaveChangesAsync` of the app writes the inbox row with the rows of the app in one transaction:

[//]: # (snippet: host-accept)
```csharp
db.Orders.Add(order);
await notifications.AcceptAsync(new TestEvent("order 1001"), new MessageContext(eventId), ct);
await db.SaveChangesAsync(ct);
```

With no save, nothing is stored. An event id that is stored fails the save with the `DbUpdateException` of EF Core, so the rows of the app are not stored a second time. A second `AcceptAsync` of the same id in one scope adds nothing more. An interceptor on the context of the app wakes the inbox loop after the commit of a save with an inbox row, or after the save with no transaction of the app. A commit of the `DbTransaction` outside EF Core gets no wake, so the loop finds the row at its next poll. The inbox loop and each other store use the store contexts. The context of the app gets the schema, the collation, the JSON type, and the dialect of the store contexts. The migrations of the app never contain the inbox table, so `MigrateMsgHatchAsync` still creates it. The startup validation fails when the context is not a scoped service, when its provider is not relational, when its model has no inbox, and when it uses another database than the store contexts. An app with no `DbContext` of its own keeps `UseEntityFrameworkStores` with no type parameter. Each provider package has the same generic setup method, for example `UseEntityFrameworkPostgreSqlStores<TContext>`.

## Claim

A claim takes the due messages in the order of their due time, and then in the order of their add. The store reads the due candidates with a LINQ query, and claims those that are still pending and due with one `ExecuteUpdate` and a new claim token. When another dispatcher took a candidate first, the store reads the next candidates, until it has the maximum count or no due message is left.

Each claim adds 1 to the column `ClaimCount` of a claimed message, in the statement of the claim, and a release subtracts 1. The dispatch loops of `MsgHatch` read the count: a message with more than 5 claims with no recorded try ends with `FailureTypes.TooManyClaims`, with no send and no pipeline run.

## Collation

An id of a tenant, a company, or a user is case-sensitive, so `t1` and `T1` are two tenants. Use a case-sensitive collation of the text columns: the option `TextCollation` sets it, or else the dialect of a provider package, or else the database. The default collation of SQLite, `BINARY`, is case-sensitive.

## JSON columns

The columns `Content`, `Trace`, `Tries`, and `DisabledChannels` hold JSON documents. Their type comes from the option `JsonColumnType`, or else from the dialect of a provider package, or else it is the text type of the provider. The PostgreSQL package gives `json`, which checks each write. The SQL Server package keeps `nvarchar(max)`, because the type `json` needs SQL Server 2025 or Azure SQL. The stores keep the JSON work in C#, and a JSON column has no collation, because no query compares or sorts a document.

## Errors

A store gives each failure as a `Failure` value. It classifies an exception in this order, and the first result that is not null wins:

1. A cancelled token gives `FailureTypes.OperationCancelled`.
2. The exception classifiers of the host, in the order of their registration.
3. The dialect of the provider package. The SQL Server and PostgreSQL packages give `FailureTypes.Rejected` for a missing permission or a failed login, and `FailureTypes.ValidationFailed` for a missing table or column and for a value that is too long.
4. The built-in mapping: `FailureTypes.Unavailable` for each other database failure, and `FailureTypes.SerializationFailed` for a stored value that a person changed into an invalid value.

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

    public FailureType? Classify(Exception exception) =>
        exception.GetBaseException() is SqliteException { SqliteErrorCode: _readOnly } ? FailureTypes.Rejected : null;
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

A provider package implements `IEntityFrameworkStoreDialect` of the namespace `MsgHatch.Data.EFCore.Providers`: the name of the EF Core provider that it serves, the default collation, the error type of a database exception, the code of a database exception, and an optional claim statement. The message of a store error is the name of the exception type and that code, for example `SqlException (1205)`, never the text of the exception. With no dialect, the code is the SQLSTATE. Its migrations derive from `EntityFrameworkStoreMigration` and `EntityFrameworkStoreModelSnapshot` of the namespace `MsgHatch.Data.EFCore.Migrations`, so each migration takes the schema and the collation of the options at run time. The package gives the dialect to the contexts with `UseEntityFrameworkStoreDialect`. The base package gives the claim statement the quoted names of the table, the columns, and the parameters in `ClaimStatementNames`, and runs it with `FromSqlRaw`. The statement adds 1 to the column of `ClaimStatementNames.ClaimCount`. A statement that does not add 1 keeps the count 0, so its messages get no claim limit. The startup validation fails when the dialect serves another provider than the provider of the context. With `CustomizeEntity`, a dialect changes the inbox table in a context of the host for its provider, for example the type of a column. The default does nothing.

A database with no schemas inside it, for example MySQL, where a schema is a database, has a dialect with `HasSchemas` false. Then each table and each history table gets the prefix `MsgHatch` and no schema, for example `MsgHatchOutbox` and `__MsgHatchStoreMigrations`, in the database of the connection. The names of the indexes do not change. The option `Schema` then has no effect, so the startup validation fails when it is not the default `msghatch`.

## Health check

The inbox store and the outbox store implement `CheckHealthAsync` of the health role `IStoreHealthCheck` of their dispatch store. It runs a query of no row on its table on each provider, so a missing table gives an error. The check changes no message. `WithInboxStoreHealthCheck` and `WithOutboxStoreHealthCheck` of `MsgHatch` call it, and a successful claim of a dispatch loop within `TrafficWindow` saves the call.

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

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Data.EFCore.SqlServer](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.EFCore.SqlServer)
- [MsgHatch.Data.EFCore.PostgreSql](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.EFCore.PostgreSql)
- [MsgHatch.Data.EFCore.MySql](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.EFCore.MySql)
- [MsgHatch.Subscriptions.Data.EFCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Data.EFCore)
