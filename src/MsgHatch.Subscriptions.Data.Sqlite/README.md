# MsgHatch.Subscriptions.Data.Sqlite

The SQLite subscription store of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The package keeps the subscriptions in the database of `MsgHatch.Data.Sqlite`, with one store instance for each tenant key. The store creates its tables at the first use of a connection string.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Data.Sqlite
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseSqliteStores()
    .UseSubscriptions()
    .UseSqliteSubscriptionStore();
```

`UseSqliteSubscriptionStore` shares `SqliteStoreOptions` with `UseSqliteStores`: the options bind from the section `Sqlite` under the root of `AddMsgHatch`, by default `MsgHatch:Sqlite`. A value from code here and in `UseSqliteStores` fails the startup validation, so set a value from code in one place only.

With one database file for each tenant, `UseSqliteTenantSubscriptionStore` keeps the subscriptions of each tenant in the file of that tenant. It shares `SqliteTenantStoreOptions` with `UseSqliteTenantStores` of `MsgHatch.Data.Sqlite`.

## Options

The options are `SqliteStoreOptions` of `MsgHatch.Data.Sqlite`:

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "Sqlite": {
      "ConnectionString": "Data Source=msghatch.db"
    }
  }
}
```

A call of the store with a cancelled token gives `FailureTypes.OperationCancelled`, and opens no connection. A write that finds the database busy waits in SQLite for the command timeout of the connection string (`Default Timeout`, 30 seconds by default). `Microsoft.Data.Sqlite` does not stop this wait when the token cancels, so a stop of the host can wait up to this timeout.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions)
- [MsgHatch.Data.Sqlite](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.Sqlite)
