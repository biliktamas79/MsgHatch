# MsgHatch.Data.Sqlite

The SQLite stores of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package implements `IInboxStore`, `IOutboxStore`, `IRegistrySettingsStore`, and `ITenantRegistryStore` of `MsgHatch` in one SQLite database file, or in one file for each tenant. The stores create their tables at the first use of a connection string. At that time, a database file of the schema version 1 gets the column `ClaimCount` in both message tables, and the schema version 2, in one transaction.

SQLite allows one writer at a time, so the claims and the try records of all dispatchers wait for each other. The stores suit one machine and a moderate volume. The database file must be on a local disk.

## Install

```shell
dotnet add package MsgHatch.Data.Sqlite
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseSqliteStores();
```

`UseSqliteStores` binds `SqliteStoreOptions` from the section `Sqlite` under the root of `AddMsgHatch`, by default `MsgHatch:Sqlite`, and validates them at the start of the host. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseSqliteStores("Data Source=msghatch.db");
```

## One database file for each tenant

`UseSqliteTenantStores` keeps the messages of each tenant in a file of its own. The selected tenant source gives the tenants that the dispatch loops ask. `UseTenantSource<TTenantSource>()` of `MsgHatch` selects a source of the host. With no selected source, the startup validation fails. The management routes ask the source with `ContainsAsync` for one tenant, so a source that reads a database overrides it with a query of one tenant. The system file keeps the messages with no tenant, the down states of the channels, and the registry settings.

[//]: # (snippet: tenants)
```csharp
services.AddMsgHatch()
    .UseTenantSource<ShopTenants>()
    .UseSqliteTenantStores();
```

`UseSqliteTenantStores<TTenantSource>()` stays, and selects the source of the host and the stores in one call.

[//]: # (options: SqliteTenantStoreOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `TenantConnectionString` | `string` | none | Required. It must contain `{tenant}`, which the stores replace with the tenant id, escaped as a file name, for example `%6^eul` for the tenant `nul`. The folder must exist. |
| `SystemConnectionString` | `string` | none | Required. The connection string of the system database. It must not contain `{tenant}`. |

[//]: # (snippet: tenant-options)
```json
{
  "MsgHatch": {
    "SqliteTenants": {
      "TenantConnectionString": "Data Source=data/msghatch-{tenant}.db",
      "SystemConnectionString": "Data Source=data/msghatch.db"
    }
  }
}
```

## Health check

The inbox store and the outbox store implement `CheckHealthAsync` of the health role `IStoreHealthCheck` of their dispatch store. It reads no row of its table, so a missing file or a missing table gives an error. The check changes no message. `WithInboxStoreHealthCheck` and `WithOutboxStoreHealthCheck` of `MsgHatch` call it, and a successful claim of a dispatch loop within `TrafficWindow` saves the call.

## Options

[//]: # (options: SqliteStoreOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `ConnectionString` | `string` | none | Required. The connection string of the one database of the stores. It must not contain `{tenant}`. |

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

A call of a store with a cancelled token gives `FailureTypes.OperationCancelled`, and opens no connection. A write that finds the database busy waits in SQLite for the command timeout of the connection string (`Default Timeout`, 30 seconds by default). `Microsoft.Data.Sqlite` does not stop this wait when the token cancels, so a stop of the host can wait up to this timeout.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Data.FileSystem](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.FileSystem)
- [MsgHatch.Subscriptions.Data.Sqlite](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Data.Sqlite)
