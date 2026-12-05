# MsgHatch.Subscriptions.Data.EFCore.PostgreSql

The PostgreSQL package of the EF Core subscription store of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). It adds to `MsgHatch.Subscriptions.Data.EFCore`:

- The collation `C` of the ids and the names, from the dialect of `MsgHatch.Data.EFCore.PostgreSql`, so an id is case-sensitive.
- The schema migrations of `MsgHatchSubscriptionDbContext` for PostgreSQL.
- A setup with one call.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Data.EFCore.PostgreSql
```

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseEntityFrameworkPostgreSqlStores(connectionString)
    .UseSubscriptions()
    .UseEntityFrameworkPostgreSqlSubscriptionStore(connectionString);
```

`UseEntityFrameworkPostgreSqlSubscriptionStore` calls `UseEntityFrameworkSubscriptionStore` of `MsgHatch.Subscriptions.Data.EFCore` with `UseNpgsql`, the dialect of `MsgHatch.Data.EFCore.PostgreSql`, and the migrations of this package. The store shares `EntityFrameworkStoreOptions` with the EF Core stores, from the section `EntityFramework` under the root of `AddMsgHatch`, by default `MsgHatch:EntityFramework`. An optional action changes the Npgsql options, for example a retry on a transient failure.

## Schema migrations

`MigrateMsgHatchAsync` of `MsgHatch.Data.EFCore` applies the migrations of each registered MsgHatch context. The subscription context has the history table `__SubscriptionMigrations` in the schema of the options, next to `__StoreMigrations` of the stores:

[//]: # (snippet: migrate)
```csharp
await serviceProvider.MigrateMsgHatchAsync(ct: cancellationToken);
```

`ScriptMsgHatchMigrations` gives one idempotent script of the migrations of both contexts, and the option `RequireCurrentSchema` checks the history tables of both contexts at the start of the host.

## Version history

### 0.24.1 (2026-12-05)

- The package depends on `MsgHatch.Data.EFCore.PostgreSql` with the exact version 0.24.1 (D372), which writes the waiting notifications of its signal at the dispose (D467). Update the two packages together.

### 0.23.0 (2026-12-05)

- The package depends on `MsgHatch.Data.EFCore.PostgreSql` with the exact version 0.23.0 (D372), which gives the listening connection of the PostgreSQL signal a `Timeout` of 5 seconds (D461). Update the two packages together.

### 0.19.0 (2026-12-04)

- `UseEntityFrameworkPostgreSqlSubscriptionStore` has `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because EF Core is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.
- The package depends on `MsgHatch.Data.EFCore.PostgreSql` with the exact version 0.19.0 (D372), which marks its setup methods with `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400). Update the two packages together.

### 0.16.1 (2026-12-03)

- The package depends on `MsgHatch.Data.EFCore.PostgreSql` with the exact version 0.16.1 (D372), which has fixes of phase 65. Update the two packages together.

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.EFCore.PostgreSql` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The README uses the synchronous `ScriptMsgHatchMigrations` of `MsgHatch.Data.EFCore` 0.16.0 (D379).
- The new migration `QueryIndexes` adds `Level` to the index `IX_Subscription_Type`, and adds the indexes `IX_Subscription_Company` and `IX_Subscription_User`. `MigrateMsgHatchAsync` applies it (D385).

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.7.0 (2026-11-25)

- Breaking: the new column `OwnerKey` holds the SHA-256 of the 7 key values of a subscription, and the unique index `UX_Subscription_Owner` has only this column. The new index `IX_Subscription_Type` on the tenant and the message type serves the delivery read. The new `Initial` migration of the package creates them, so a database of an earlier version needs a new database or a manual change.

### 0.5.0 (2026-11-24)

- Breaking: the columns `Settings` and `NamedUsers` are `json`, not `text`, and have no collation. The option `JsonColumnType` selects another type, for example `jsonb`.
- Breaking: the table, the index, and the history table drop the prefix `MsgHatch`: `Subscription`, `UX_Subscription_Owner`, and `__SubscriptionMigrations`. The SQLite and MongoDB stores keep the prefix. The `Initial` migration of the package creates the new names.

### 0.4.0 (2026-11-24)

- The first version: `UseEntityFrameworkPostgreSqlSubscriptionStore`, the collation of the dialect of `MsgHatch.Data.EFCore.PostgreSql`, and the migrations of `MsgHatchSubscriptionDbContext` for PostgreSQL.
