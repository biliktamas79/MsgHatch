# MsgHatch.Data.MongoDb

The MongoDB stores of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package implements `IInboxStore`, `IOutboxStore`, and `IRegistrySettingsStore` of `MsgHatch.Domain` on one MongoDB database. It also has a dispatch signal: a change stream on the same database wakes the dispatch loops of each host at an insert into the inbox or the outbox.

## Install

```shell
dotnet add package MsgHatch.Data.MongoDb
```

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseMongoDbStores();
```

`UseMongoDbStores` binds `MongoDbStoreOptions` from the section `MongoDb` under the root of `AddMsgHatch`, by default `MsgHatch:MongoDb`, and validates them at the start of the host. It registers an `IMongoClient` for the connection string when the host has not registered one. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseMongoDbStores(o => o.DatabaseName = "shop-messages");
```

## Options

[//]: # (options: MongoDbStoreOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `ConnectionString` | `string` | none | Required. The connection string of the MongoDB server. |
| `DatabaseName` | `string` | `msghatch` | Required. Only ASCII letters, digits, `_`, and `-`, and at most 63 characters. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "MongoDb": {
      "ConnectionString": "mongodb://127.0.0.1:27017/?replicaSet=rs0",
      "DatabaseName": "msghatch"
    }
  }
}
```

## Dispatch signal between hosts

`UseMongoDbDispatchSignal` wakes the dispatch loops of each host of the system, also on another machine, through one change stream on the database of the stores. A change stream needs a replica set. The startup validation fails when the host does not use the MongoDB stores, or when `EnablePolling` of the inbox or the outbox is false. A broken change stream only delays a send until the next poll.

[//]: # (snippet: signal)
```csharp
services.AddMsgHatch()
    .UseMongoDbStores()
    .UseMongoDbDispatchSignal();
```

## Version history

### 0.16.1 (2026-12-03)

- The signal implements `IAsyncDisposable`: `DisposeAsync` stops the watch and the inserts, and returns when both ended, so no loop uses the client after the container disposed the signal (F-13). Before, the dispose only cancelled. `Dispose` still only cancels, for a container that disposes synchronously.

### 0.16.0 (2026-12-02)

- The inbox store completes or fails a received message only when its stored lease end equals the lease end of the claimed message, and else gives `Errors.Conflict` (D373). So a late result after a lost lease no longer changes the message of a second claim.
- Breaking: `MongoDbDispatchSignal` and `MongoDbStoreOptionsValidator` are internal, because only the setup methods build them (D380). A host selects the signal with `UseMongoDbDispatchSignal`, and the setup validates the options at the start, as before.
- Breaking: `QueryAsync` of the inbox store and of the outbox store gives `Errors.ValidationFailed` for a limit below 1. Before, MongoDB read each document of the tenant for the limit 0 (D385).
- The outbox has the new index `IX_MsgHatchOutbox_Purge` on `delivery.status` and `delivery.lastTryAtUtc.t` for the purge. The store creates it at the first use (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.
- Breaking: The field `flags` is an `Int64`, and a query finds a test message by its bit with `$bitsAllSet` and `$bitsAllClear` (D375). The store converts no text of a database of an earlier version, so delete its messages, or set `flags` to `NumberLong(1)` for the text `Test` and to `NumberLong(0)` for each other text. The store creates no index on `flags`, because a bit test cannot seek in it. A database of an earlier version keeps `IX_MsgHatchInbox_Flags` and `IX_MsgHatchOutbox_Flags` until a host drops them.

### 0.15.0 (2026-12-02)

- Fix: a JSON number with more digits than a BSON decimal gives `Errors.SerializationFailed` with no digits of the number in its message, so the log records of the store wrappers have no payload value.

### 0.8.0 (2026-11-26)

- Breaking: the constant `MongoDbStoreOptions.SectionName` is removed. `MongoDbStoreOptions.SectionKey` is `MongoDb`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:MongoDb`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `MongoDB.Driver` within the major 3 at the time of the pack, not on 3.14.0. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the MongoDB inbox, outbox, and registry settings stores with `UseMongoDbStores`, and the change stream dispatch signal with `UseMongoDbDispatchSignal`.
