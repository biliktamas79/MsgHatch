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

## Quick start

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

    public FailureType? Classify(Exception exception) =>
        exception.GetBaseException() is SqliteException { SqliteErrorCode: _readOnly } ? FailureTypes.Rejected : null;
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

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions)
- [MsgHatch.Data.EFCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.EFCore)
- [MsgHatch.Subscriptions.Data.EFCore.SqlServer](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Data.EFCore.SqlServer)
- [MsgHatch.Subscriptions.Data.EFCore.PostgreSql](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Data.EFCore.PostgreSql)
- [MsgHatch.Subscriptions.Data.EFCore.MySql](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Data.EFCore.MySql)
