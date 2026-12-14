# MsgHatch.Subscriptions.Data.EFCore.MySql

The MySQL package of the EF Core subscription store of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). It adds to `MsgHatch.Subscriptions.Data.EFCore`:

- The collation `utf8mb4_bin` of the ids and the names, from the dialect of `MsgHatch.Data.EFCore.MySql`, so an id is case-sensitive.
- The table `MsgHatchSubscription` in the database of the connection, because a schema of MySQL is a database.
- The schema migrations of `MsgHatchSubscriptionDbContext` for MySQL, with the unique index of the hash `OwnerKey`. MySQL refuses an index key of more than 3,072 bytes, and the 7 values of the key of a subscription have more.
- A setup with one call.

The package needs MySQL 8.4 or later. The packages have no test on MariaDB, and do not support it.

The package uses the provider `Microting.EntityFrameworkCore.MySql` through `MsgHatch.Data.EFCore.MySql`, for these reasons:

- It has the MIT license.
- It supports EF Core 10, and its tests run on MySQL and on MariaDB.
- The Oracle provider `MySql.EntityFrameworkCore` has the license `GPL-2.0-only WITH Universal-FOSS-exception-1.0`, which limits a closed-source host that ships its binaries. It also supports MySQL only.
- `Pomelo.EntityFrameworkCore.MySql` has no build for EF Core 10.

The public API of the package has one type of the provider: `MySqlDbContextOptionsBuilder` of the optional hook of the setup method. A later move to another provider can change this type, so it can break a host that uses the hook.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Data.EFCore.MySql
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseEntityFrameworkMySqlStores(connectionString)
    .UseSubscriptions()
    .UseEntityFrameworkMySqlSubscriptionStore(connectionString);
```

`UseEntityFrameworkMySqlSubscriptionStore` calls `UseEntityFrameworkSubscriptionStore` of `MsgHatch.Subscriptions.Data.EFCore` with `UseMySql`, the dialect of `MsgHatch.Data.EFCore.MySql`, and the migrations of this package. The store shares `EntityFrameworkStoreOptions` with the EF Core stores, from the section `EntityFramework` under the root of `AddMsgHatch`, by default `MsgHatch:EntityFramework`. The option `Schema` has no effect on MySQL, so the startup validation fails when it is not the default `msghatch`. The server version of the provider comes from the option `ServerVersion` of `EntityFrameworkMySqlStoreOptions` of `MsgHatch.Data.EFCore.MySql`, from the section `EntityFrameworkMySql`, by default `MsgHatch:EntityFrameworkMySql:ServerVersion` with the value `8.4.0-mysql`. The setup of the stores and the setup of the subscription store use the same value.

## Schema migrations

`MigrateMsgHatchAsync` of `MsgHatch.Data.EFCore` applies the migrations of each registered MsgHatch context. The subscription context has the history table `__MsgHatchSubscriptionMigrations` in the database of the connection, next to `__MsgHatchStoreMigrations` of the stores:

[//]: # (snippet: migrate)
```csharp
await serviceProvider.MigrateMsgHatchAsync(ct: cancellationToken);
```

`ScriptMsgHatchMigrations` gives one idempotent script of the migrations of both contexts, which needs the `mysql` client or another client that knows `DELIMITER`. The option `RequireCurrentSchema` checks the history tables of both contexts at the start of the host.

## Options

The package has no options of its own. The options of the stores are in the README of [MsgHatch.Subscriptions.Data.EFCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Data.EFCore).

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Subscriptions.Data.EFCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Data.EFCore)
- [MsgHatch.Data.EFCore.MySql](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.EFCore.MySql)
