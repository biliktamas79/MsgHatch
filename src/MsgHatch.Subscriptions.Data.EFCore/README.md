# MsgHatch.Subscriptions.Data.EFCore

The EF Core subscription store of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch), on each relational EF Core provider. The package keeps the subscriptions on the tables of `MsgHatchSubscriptionDbContext`, through a pooled `IDbContextFactory`, with one store instance for each tenant key.

For SQL Server, use the package `MsgHatch.Subscriptions.Data.EFCore.SqlServer`. It adds the binary collation, the schema migrations, and a setup with one call. For PostgreSQL, use the package `MsgHatch.Subscriptions.Data.EFCore.PostgreSql`, with the collation `C`. For MySQL, use the package `MsgHatch.Subscriptions.Data.EFCore.MySql`, with the collation `utf8mb4_bin` and the table `MsgHatchSubscription`. For another provider, add the EF Core provider and the migrations of the host.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Data.EFCore
dotnet add package Microsoft.EntityFrameworkCore.Sqlite
```

For SQL Server:

```shell
dotnet add package MsgHatch.Subscriptions.Data.EFCore.SqlServer
```

For PostgreSQL:

```shell
dotnet add package MsgHatch.Subscriptions.Data.EFCore.PostgreSql
```

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseEntityFrameworkStores(o => o.UseSqlite(connectionString))
    .UseSubscriptions()
    .UseEntityFrameworkSubscriptionStore(o => o.UseSqlite(connectionString));
```

The argument sets the provider and the connection of the contexts. The startup validation fails for a provider that is not relational. Use a case-sensitive collation of the text columns, so that two tenants that differ only in case stay apart: the option `TextCollation` sets it, or else the dialect of a provider package, or else the database. `UseEntityFrameworkSubscriptionStore` shares `EntityFrameworkStoreOptions` with `UseEntityFrameworkStores` of `MsgHatch.Data.EFCore`: the options bind from the section `EntityFramework` under the root of `AddMsgHatch`, by default `MsgHatch:EntityFramework`.

With the SQL Server packages, one call for each context selects the store, the dialect of SQL Server, and the migrations of the package:

[//]: # (snippet: setup-sqlserver)
```csharp
services.AddMsgHatch()
    .UseEntityFrameworkSqlServerStores(connectionString)
    .UseSubscriptions()
    .UseEntityFrameworkSqlServerSubscriptionStore(connectionString);
```

The PostgreSQL packages do the same with the dialect of PostgreSQL:

[//]: # (snippet: setup-postgresql)
```csharp
services.AddMsgHatch()
    .UseEntityFrameworkPostgreSqlStores(connectionString)
    .UseSubscriptions()
    .UseEntityFrameworkPostgreSqlSubscriptionStore(connectionString);
```

## JSON columns

The columns `Settings` and `NamedUsers` hold JSON documents. They get the type of the option `JsonColumnType`, or else of the dialect, or else the text type of the provider, as the JSON columns of `MsgHatch.Data.EFCore`. A JSON column has no collation.

## Errors

The store classifies an exception in the order of the EF Core stores of `MsgHatch.Data.EFCore`: a cancelled token, the classifiers of the host, the dialect of the provider package, and then the built-in mapping. The client of a classifier is the subscription context, so `IExceptionClassifier<MsgHatchSubscriptionDbContext>` serves only the subscription store:

[//]: # (snippet: classifier)
```csharp
services.AddMsgHatch()
    .UseEntityFrameworkStores(o => o.UseSqlite(connectionString))
    .UseSubscriptions()
    .UseEntityFrameworkSubscriptionStore(o => o.UseSqlite(connectionString))
    .AddExceptionClassifier<MsgHatchSubscriptionDbContext, SqliteReadOnlySubscriptionsClassifier>();
```

[//]: # (snippet: classifier-type)
```csharp
public sealed class SqliteReadOnlySubscriptionsClassifier : IExceptionClassifier<MsgHatchSubscriptionDbContext>
{
    private const int _readOnly = 8;

    public ErrorType? Classify(Exception exception) =>
        exception.GetBaseException() is SqliteException { SqliteErrorCode: _readOnly } ? Errors.Rejected : null;
}
```

## Schema migrations

`MigrateMsgHatchAsync` of `MsgHatch.Data.EFCore` applies the migrations of each registered MsgHatch context, and only it changes the schema. The subscription context has the history table `__SubscriptionMigrations` in the schema of the options. With the dialect of a database with no schemas, the table is `MsgHatchSubscription` and the history table is `__MsgHatchSubscriptionMigrations`, with no schema:

[//]: # (snippet: migrate)
```csharp
await serviceProvider.MigrateMsgHatchAsync(ct: cancellationToken);
```

The README of `MsgHatch.Data.EFCore` describes the migration step: a migration with its own provider setup, the idempotent script, the option `RequireCurrentSchema`, and the migrations that a host generates for a provider with no MsgHatch package.

## Options

The options are `EntityFrameworkStoreOptions` of `MsgHatch.Data.EFCore`:

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "EntityFramework": {
      "Schema": "msghatch"
    }
  }
}
```

## Version history

### 0.24.2 (2026-12-05)

- The package depends on `MsgHatch.Data.EFCore` with the exact version 0.24.2 (D372), which catches an exception of the inbox wake after the commit of the host (D469). Update the two packages together.

### 0.24.0 (2026-12-05)

- The package depends on `MsgHatch.Data.EFCore` with the exact version 0.24.0 (D372), which releases the claimed messages that did not start at a stop of the host (D457). Update the two packages together.

### 0.22.0 (2026-12-05)

- The package depends on `MsgHatch.Data.EFCore` with the exact version 0.22.0 (D372), which adds `CheckHealthAsync` to its inbox store and its outbox store (D441). Update the two packages together.

### 0.19.0 (2026-12-04)

- `UseEntityFrameworkSubscriptionStore` has `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because EF Core is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.
- The package depends on `MsgHatch.Data.EFCore` with the exact version 0.19.0 (D372), which marks its setup methods with `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400). Update the two packages together.

### 0.18.0 (2026-12-04)

- The package depends on `MsgHatch.Data.EFCore` with the exact version 0.18.0 (D372), which keeps the response of the provider with each publish try (D409). Update the two packages together.

### 0.16.1 (2026-12-03)

- With `MsgHatch.Data.EFCore` 0.16.1, a cancel that the provider reports as a database exception gives `Errors.OperationCancelled`, and a timeout of the connection pool gives `Errors.Unavailable` (E-4, E-5).
- Of two parallel writes of one owner, an error that the execution strategy of the provider puts into an `InvalidOperationException`, as Npgsql does for a serialization failure, gives `Errors.Conflict` for the second write, or writes it again, as a deadlock does (D385). Before, the exception left the store.

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.EFCore` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The store gives the subscriptions in pages in the ordinal order of the id text, and counts them for each message type and level (D377).
- `FindForDeliveryAsync` reads the companies and the users in batches of 1,000 ids of each list, so a delivery to more users than the parameter limit of the provider, for example 2,100 on SQL Server, no longer fails (D385).
- The index `IX_Subscription_Type` adds `Level`, and the new indexes `IX_Subscription_Company` and `IX_Subscription_User` serve the companies and the users of `FindForDeliveryAsync` (D385). A host with migrations of its own adds a migration.
- `AddAsync` and `UpdateAsync` check the rules 2.4.1 to 2.4.3 of the subscription domain in one serializable transaction with the write, and give `Errors.Conflict` (D385). Of two parallel writes of one owner that the database ends with a deadlock or a serialization failure, the store gives `Errors.Conflict` for the second, or writes it again.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- The store reads and writes the recipient kind `Addresses` of `MsgHatch.Subscriptions` 0.13.0 (D351). The kind stays text, and the address lists stay in the settings JSON, so the stored format does not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.7.0 (2026-11-25)

- Breaking: the new column `OwnerKey` holds the SHA-256 of the 7 key values of a subscription: the tenant, the message type, the level, the company, the user, the channel, and the recipient kind. The unique index `UX_Subscription_Owner` has only this column, so it has 32 bytes on each provider, also on MySQL, which refuses an index key of more than 3,072 bytes. The key compares bytes, so a `TextCollation` that ignores case gives one owner for each spelling of an id. The new index `IX_Subscription_Type` on the tenant and the message type serves the delivery read. A host with migrations of its own makes them again.
- The new package `MsgHatch.Subscriptions.Data.EFCore.MySql` ships the migrations for MySQL.
- With the dialect of a database with no schemas, the table is `MsgHatchSubscription` and the history table is `__MsgHatchSubscriptionMigrations`, with no schema.

### 0.5.0 (2026-11-24)

- Breaking: the columns `Settings` and `NamedUsers` get the JSON type of the option `JsonColumnType` or of the dialect, or else the text type of the provider, and no collation.
- The store asks the classifiers `IExceptionClassifier<MsgHatchSubscriptionDbContext>` of the host, then the dialect, and then the built-in mapping. Its constructor gets the optional parameter `classifiers`, and the setup method gives it the registered classifiers.
- Breaking: the table, the index, and the history table drop the prefix `MsgHatch`: `Subscription`, `UX_Subscription_Owner`, and `__SubscriptionMigrations`. The SQLite and MongoDB stores keep the prefix. A host with migrations of its own makes them again.

### 0.4.0 (2026-11-24)

- The new package `MsgHatch.Subscriptions.Data.EFCore.PostgreSql` ships the migrations for PostgreSQL. This package does not change.

### 0.3.0 (2026-11-24)

- Breaking: the package no longer gives the text columns the collation `Latin1_General_100_BIN2` on SQL Server. The collation comes from the option `TextCollation` of `EntityFrameworkStoreOptions`, or else from the dialect of a provider package, or else from the database.
- The store runs on each relational EF Core provider, for example SQLite. The startup validation fails only for a provider that is not relational.
- The migration step of `MsgHatch.Data.EFCore` applies the migrations of `MsgHatchSubscriptionDbContext` with the history table `__MsgHatchSubscriptionMigrations`. The new package `MsgHatch.Subscriptions.Data.EFCore.SqlServer` ships the migrations for SQL Server.

### 0.1.0 (2026-11-22)

- The first version: the EF Core subscription store with `UseEntityFrameworkSubscriptionStore`, with SQL Server as the provider.
