# MsgHatch.Data.Sqlite

The SQLite stores of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package implements `IInboxStore`, `IOutboxStore`, `IRegistrySettingsStore`, and `ITenantRegistryStore` of `MsgHatch.Domain` in one SQLite database file, or in one file for each tenant. The stores create their tables at the first use of a connection string.

SQLite allows one writer at a time, so the claims and the try records of all dispatchers wait for each other. The stores suit one machine and a moderate volume. The database file must be on a local disk.

## Install

```shell
dotnet add package MsgHatch.Data.Sqlite
```

## Setup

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

A call of a store with a cancelled token gives `Errors.OperationCancelled`, and opens no connection. A write that finds the database busy waits in SQLite for the command timeout of the connection string (`Default Timeout`, 30 seconds by default). `Microsoft.Data.Sqlite` does not stop this wait when the token cancels, so a stop of the host can wait up to this timeout.

## One database file for each tenant

`UseSqliteTenantStores` keeps the messages of each tenant in a file of its own. The selected tenant source gives the tenants that the dispatch loops ask (D393). `UseTenantSource<TTenantSource>()` of `MsgHatch.Domain` selects a source of the host. With no selected source, the startup validation fails. The management routes ask the source with `ContainsAsync` for one tenant, so a source that reads a database overrides it with a query of one tenant. The system file keeps the messages with no tenant, the down states of the channels, and the registry settings.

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
| `TenantConnectionString` | `string` | none | Required. It must contain `{tenant}`, which the stores replace with the tenant id, escaped as a file name. The folder must exist. |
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

The inbox store and the outbox store implement `CheckHealthAsync` of their dispatch store (D441). It reads no row of its table, so a missing file or a missing table gives an error. The check changes no message. `WithInboxStoreHealthCheck` and `WithOutboxStoreHealthCheck` of `MsgHatch.Domain` call it, and a successful claim of a dispatch loop within `TrafficWindow` saves the call (D434).

## Version history

### 0.24.0 (2026-12-05)

- The inbox store and the outbox store implement `ReleaseAsync`: they release a claimed message that the same claim still has (D457), with no change of the stored format or the schema. One `UPDATE` releases the messages of one lease end, and for the inbox of one tenant (D462).

### 0.22.0 (2026-12-05)

- The inbox store and the outbox store implement `CheckHealthAsync` with a read of the storage that changes no message (D441).

### 0.19.0 (2026-12-04)

- The type parameter `TTenantSource` of `UseSqliteTenantStores<TTenantSource>` has the attribute `DynamicallyAccessedMembers(PublicConstructors)`, so a trimmed host keeps the public constructors of the tenant source (D399). The package sets `IsAotCompatible`, so the trim and AOT analyzers check its code in each build. The API does not change. A host that runs the trim analyzer and gives its own type parameter to `UseSqliteTenantStores` gets IL2091, and adds the same attribute to its type parameter.

### 0.18.0 (2026-12-04)

- Each publish try in the column `Tries` has `providerResponse`, the text of the reply of the provider for a success, or null (D409). A cancel writes it as null. A try of an earlier version with no `providerResponse` reads as null, so the database keeps its format version.

### 0.17.0 (2026-12-04)

- `UseSqliteTenantStores()` has an overload with no type parameter, which takes the tenant source that another setup method selects, for example `UseTenantSource<TTenantSource>()` (D393). With no selected source, the startup validation fails. The overload with a type parameter stays.
- `UseSqliteStores` registers `SqliteTenantRegistryStore`, the tenant registry of D391, in the table `MsgHatchTenantEntry` of the database, and `UseSqliteTenantStores` registers it on the system file. With `UseStoredTenants` of `MsgHatch.Domain`, the tenants of the table are the tenant source, so `UseSqliteTenantStores` claims the files of the tenants of the registry. The schema creates the table with `CREATE TABLE IF NOT EXISTS` at the first connection, and the schema version stays 1, because an older instance reads no tenant table.

### 0.16.1 (2026-12-03)

- The inbox, outbox, and registry settings stores give `Errors.OperationCancelled` for a cancelled token, and open no connection (D-15). `Microsoft.Data.Sqlite` does not stop the wait for a busy database when the token cancels, so a stop can wait up to the command timeout. The section Options says so.
- A SQLite error gives an error type by its code (D-14): a read-only database or a refused permission gives `Rejected`, a corrupt file or a file that is not a database gives `SerializationFailed`, and each other error gives `Unavailable`. So a sender does not try again an error that a retry cannot fix.
- A null query or a null list of ids throws `ArgumentNullException` before the store opens a connection. Before, it gave `SerializationFailed` (D-14).
- The file and folder names of an id come from one string, with no string for each character (H-16). The names do not change.

### 0.16.0 (2026-12-02)

- The inbox store completes or fails a received message only when its stored lease end equals the lease end of the claimed message, and else gives `Errors.Conflict` (D373). So a late result after a lost lease no longer changes the message of a second claim.
- The stores read the highest version of `MsgHatchSchema` at the first use, and give `Errors.UnsupportedVersion` for a version that is newer than the code (D376).
- Breaking: `SqliteStoreOptionsValidator` and `SqliteTenantStoreOptionsValidator` are internal, because only the setup methods build them (D380). The setup validates the options at the start, as before.
- The outbox has the new partial index `IX_MsgHatchOutbox_Purge`, which gives the finished messages in the order of the purge. The schema creates it at the first connection, so an existing database gets it with no step of the host (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.
- Breaking: The column `Flags` is an `INTEGER`, and a query finds a test message by its bit (D375). The store converts no text of a database file of an earlier version, so delete the file, or set `Flags` to 1 for the text `Test` and to 0 for each other text. The store creates no index on `Flags`, because a bit test cannot seek in it. A file of an earlier version keeps `IX_MsgHatchInbox_Flags` and `IX_MsgHatchOutbox_Flags` until a host drops them.

### 0.12.0 (2026-12-01)

- Breaking: `UseSqliteTenantStores` puts each `.` of a tenant id into `{tenant}` as `%2E` (D359). So the tenant `acme.com` gives `msghatch-acme%2Ecom.db`, not `msghatch-acme.com.db`. Rename the file of such a tenant before the update.

### 0.10.1 (2026-11-30)

- A write that finds the database busy waits in SQLite, with sleeps of 1 to 100 ms, for the command timeout of the connection string (`Default Timeout`, 30 seconds by default). Before, `Microsoft.Data.Sqlite` tried again only after sleeps of 150 ms, so a writer could lose the lock to the other writers many times in a row, for example for 2.5 seconds at 20 events each second. The API, the options, and the timeout do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constants `SqliteStoreOptions.SectionName` and `SqliteTenantStoreOptions.SectionName` are removed. `SqliteStoreOptions.SectionKey` is `Sqlite`, and `SqliteTenantStoreOptions.SectionKey` is `SqliteTenants`, the keys of the sections under the root of `AddMsgHatch`, by default `MsgHatch:Sqlite` and `MsgHatch:SqliteTenants`. The sections follow the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.Data.Sqlite` within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the SQLite inbox, outbox, and registry settings stores on one database file with `UseSqliteStores`, and one database file for each tenant with `UseSqliteTenantStores<TTenantSource>`.
