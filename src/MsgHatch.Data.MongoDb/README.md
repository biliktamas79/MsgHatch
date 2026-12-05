# MsgHatch.Data.MongoDb

The MongoDB stores of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package implements `IInboxStore`, `IOutboxStore`, `IRegistrySettingsStore`, and `ITenantRegistryStore` of `MsgHatch.Domain` on one MongoDB database. It also has a dispatch signal: a change stream on the same database wakes the dispatch loops of each host at an insert into the inbox or the outbox.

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

`UseMongoDbStores` binds `MongoDbStoreOptions` from the section `MongoDb` under the root of `AddMsgHatch`, by default `MsgHatch:MongoDb`, and validates them at the start of the host. It registers an `IMongoClient` for the connection string when the host has not registered one. With a client of the host, the stores do not read the connection string. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseMongoDbStores(o => o.DatabaseName = "shop-messages");
```

## Options

[//]: # (options: MongoDbStoreOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `ConnectionString` | `string` | none | Required when the host registers no `IMongoClient`. The connection string of the MongoDB server. |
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

## Server

The stores need MongoDB 5.0 or later. Each collection reads the primary and writes with the write concern `majority`, whatever the client of the host sets. A refused permission or login gives `Errors.Rejected`, and a document that the validator of a collection refuses gives `Errors.ValidationFailed`. The dispatcher does not try these errors again. Each other server failure gives `Errors.Unavailable`.

A store creates the indexes of its collection before its first operation, one time for each database in the process. A collection that a person drops while the host runs comes back with no index but `_id_`. It gets its indexes again at the next start of the host.

## Dispatch signal between hosts

`UseMongoDbDispatchSignal` wakes the dispatch loops of each host of the system, also on another machine, through one change stream on the database of the stores. A change stream needs a replica set. The startup validation fails when the host does not use the MongoDB stores, or when `EnablePolling` of the inbox or the outbox is false. A broken change stream only delays a send until the next poll.

[//]: # (snippet: signal)
```csharp
services.AddMsgHatch()
    .UseMongoDbStores()
    .UseMongoDbDispatchSignal();
```

`DisposeAsync` of the signal stops the watch at once, and inserts the notifications that wait for at most 2 seconds, so a loop of another host claims the released messages of the stop at once (D467). `Dispose` stops both at once. At the stop, the signal closes the cursor of the watch in the background, because MongoDB.Driver waits up to 10 seconds for the kill of a cursor when the server does not answer.

## Health check

The inbox store and the outbox store implement `CheckHealthAsync` of their dispatch store (D441). It sends `ping` to the database, and reads no document of its collection. The check changes no message. `WithInboxStoreHealthCheck` and `WithOutboxStoreHealthCheck` of `MsgHatch.Domain` call it, and a successful claim of a dispatch loop within `TrafficWindow` saves the call (D434).

## Version history

### 0.24.1 (2026-12-05)

- `DisposeAsync` of the MongoDB signal inserts the waiting notifications for at most 2 seconds before the writer stops, while the watch stops at once (D467). Before, the dispose stopped the writer first, so the notification of the release at the stop could be lost.
- At the stop, the signal closes the cursor of its watch in the background (D467). MongoDB.Driver waits up to 10 seconds for the kill of a cursor when the server does not answer, and this wait held `Dispose` and `DisposeAsync` for 10 seconds or more.

### 0.24.0 (2026-12-05)

- The inbox store and the outbox store implement `ReleaseAsync`: they release a claimed message that the same claim still has (D457), with no change of the stored format or the schema. One unordered bulk write releases the messages.

### 0.22.0 (2026-12-05)

- The inbox store and the outbox store implement `CheckHealthAsync` with a read of the storage that changes no message (D441).

### 0.19.0 (2026-12-04)

- `UseMongoDbStores` and `UseMongoDbDispatchSignal` have `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because the MongoDB driver is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.

### 0.18.0 (2026-12-04)

- Each publish try in the array `tries` has `providerResponse`, the text of the reply of the provider for a success, or null (D409). A cancel writes it as null. A try of an earlier version with no `providerResponse` reads as null, so the documents keep their format version.

### 0.17.0 (2026-12-04)

- `UseMongoDbStores` registers `MongoDbTenantRegistryStore`, the tenant registry of D391, in the collection `MsgHatchTenantEntry`, with the tenant id as `_id`. So a lookup of one tenant uses the index of `_id`. With `UseStoredTenants` of `MsgHatch.Domain`, the tenants of the collection are the tenant source.

### 0.16.1 (2026-12-03)

- The signal implements `IAsyncDisposable`: `DisposeAsync` stops the watch and the inserts, and returns when both ended, so no loop uses the client after the container disposed the signal (F-13). Before, the dispose only cancelled. `Dispose` still only cancels, for a container that disposes synchronously.
- A wait of the signal that is open at its dispose, or that starts after it, returns `Errors.Unavailable`, as a wait of the RabbitMQ signal does. Before, such a wait ended only when its own token cancelled.
- Each collection of the stores reads the primary and writes with the write concern `majority`, whatever the client of the host sets (F-1). Before, the collections used the settings of the client of the host, so a client with no acknowledged write broke the complete of a received message, and a client that reads a secondary could claim from an old state.
- `ConnectionString` is required only when the setup makes the `IMongoClient` (F-4). With a client of the host, the startup validation needs no connection string. With no client of the host, it also refuses a text that is not a MongoDB connection string.
- The signal adds a topic only for the name of the inbox topic or of the topic of a valid channel, as the RabbitMQ and PostgreSQL signals do (F-8). Before, each text in the field `topic` of `msghatch_signals` woke the waits of that name, and an outbox document with a channel name that is not valid ended the watch.
- The codes 13 (`Unauthorized`) and 18 (`AuthenticationFailed`) and a failed login give `Errors.Rejected`, and the code 121 (`DocumentValidationFailure`) gives `Errors.ValidationFailed`, so the dispatcher does not try them again (F-10). Before, they gave `Errors.Unavailable`. With the default settings of the driver, each failed login gives `Errors.Rejected`. With a `serverSelectionTimeoutMS` below the heartbeat interval of the driver, 10 seconds by default, a failed login after the first can come as the timeout of the server selection, which has no login error inside, so it gives `Errors.Unavailable`.
- The outbox claim reads no `tries` of a document, because the claim does not use the history of the tries (F-11).
- The README names MongoDB 5.0 as the minimum (F-10), and tells how a dropped collection gets its indexes again (F-9).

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
