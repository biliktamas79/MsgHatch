# MsgHatch.Subscriptions.Data.Sqlite

The SQLite subscription store of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The package keeps the subscriptions in the database of `MsgHatch.Data.Sqlite`, with one store instance for each tenant key. The store creates its tables at the first use of a connection string.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Data.Sqlite
```

## Setup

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

A call of the store with a cancelled token gives `Errors.OperationCancelled`, and opens no connection. A write that finds the database busy waits in SQLite for the command timeout of the connection string (`Default Timeout`, 30 seconds by default). `Microsoft.Data.Sqlite` does not stop this wait when the token cancels, so a stop of the host can wait up to this timeout.

## Version history

### 0.24.0 (2026-12-05)

- The package depends on `MsgHatch.Data.Sqlite` with the exact version 0.24.0 (D372), which releases the claimed messages that did not start at a stop of the host (D457). Update the two packages together.

### 0.22.0 (2026-12-05)

- The package depends on `MsgHatch.Data.Sqlite` with the exact version 0.22.0 (D372), which adds `CheckHealthAsync` to its inbox store and its outbox store (D441). Update the two packages together.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.
- The package depends on `MsgHatch.Data.Sqlite` with the exact version 0.19.0 (D372), which sets `IsAotCompatible` and annotates the type parameter of `UseSqliteTenantStores<TTenantSource>` (D399). Update the two packages together.

### 0.18.0 (2026-12-04)

- The package depends on `MsgHatch.Data.Sqlite` with the exact version 0.18.0 (D372), which keeps the response of the provider with each publish try (D409). Update the two packages together.

### 0.16.1 (2026-12-03)

- The store gives `Errors.OperationCancelled` for a cancelled token, and opens no connection (D-15). `Microsoft.Data.Sqlite` does not stop the wait for a busy database when the token cancels, so a stop can wait up to the command timeout. The section Options says so.

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.Sqlite` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The store reads the highest version of `MsgHatchSubscriptionSchema` at the first use, and gives `Errors.UnsupportedVersion` for a version that is newer than the code (D376).
- The store gives the subscriptions in pages in the ordinal order of the id text, and counts them for each message type and level (D377).
- The insert and the update check the rules 2.4.2 and 2.4.3 of the subscription domain in the same statement, and a change that breaks them gives `Errors.Conflict` (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- The store reads and writes the recipient kind `Addresses` of `MsgHatch.Subscriptions` 0.13.0 (D351). The kind stays text, and the address lists stay in the settings JSON, so the stored format does not change.

### 0.12.0 (2026-12-01)

- Breaking: `UseSqliteTenantSubscriptionStore` puts each `.` of a tenant id into `{tenant}` as `%2E` (D359), as `MsgHatch.Data.Sqlite` 0.12.0 does. Rename the file of such a tenant before the update.

### 0.10.1 (2026-11-30)

- The store waits for a busy database as `MsgHatch.Data.Sqlite` 0.10.1 does: in SQLite, with sleeps of 1 to 100 ms, for the command timeout of the connection string. The API, the options, and the timeout do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the SQLite subscription store with `UseSqliteSubscriptionStore`, and one file for each tenant with `UseSqliteTenantSubscriptionStore`.
