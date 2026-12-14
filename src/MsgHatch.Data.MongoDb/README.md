# MsgHatch.Data.MongoDb

The MongoDB stores of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package implements `IInboxStore`, `IOutboxStore`, `IRegistrySettingsStore`, and `ITenantRegistryStore` of `MsgHatch` on one MongoDB database. It also has a dispatch signal: a change stream on the same database wakes the dispatch loops of each host at an insert into the inbox or the outbox.

## Install

```shell
dotnet add package MsgHatch.Data.MongoDb
```

## Quick start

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

## Server

The stores need MongoDB 5.0 or later. Each collection reads the primary and writes with the write concern `majority` and the `WriteTimeout`, whatever the client of the host sets. A write that the majority does not confirm in the `WriteTimeout` gives `FailureTypes.Unavailable`. The server can keep such a write. A claim that ends with an error other than a cancel gives its messages back, so they are due again at once. A refused permission or login gives `FailureTypes.Rejected`, and a document that the validator of a collection refuses gives `FailureTypes.ValidationFailed`. The dispatcher does not try these errors again. Each other server failure gives `FailureTypes.Unavailable`.

A store creates the indexes of its collection before its first operation, one time for each database in the process. A collection that a person drops while the host runs comes back with no index but `_id_`. It gets its indexes again at the next start of the host.

## Dispatch signal between hosts

`UseMongoDbDispatchSignal` wakes the dispatch loops of each host of the system, also on another machine, through one change stream on the database of the stores. A change stream needs a replica set. The startup validation fails when the host does not use the MongoDB stores, or when `EnablePolling` of the inbox or the outbox is false. A broken change stream only delays a send until the next poll.

[//]: # (snippet: signal)
```csharp
services.AddMsgHatch()
    .UseMongoDbStores()
    .UseMongoDbDispatchSignal();
```

`DisposeAsync` of the signal stops the watch at once, and inserts the notifications that wait for at most 2 seconds, so a loop of another host claims the released messages of the stop at once. `Dispose` stops both at once. At the stop, the signal closes the cursor of the watch in the background, because MongoDB.Driver waits up to 10 seconds for the kill of a cursor when the server does not answer.

## Health check

The inbox store and the outbox store implement `CheckHealthAsync` of the health role `IStoreHealthCheck` of their dispatch store. It sends `ping` to the database, and reads no document of its collection. The check changes no message. `WithInboxStoreHealthCheck` and `WithOutboxStoreHealthCheck` of `MsgHatch` call it, and a successful claim of a dispatch loop within `TrafficWindow` saves the call.

## Options

[//]: # (options: MongoDbStoreOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `ConnectionString` | `string` | none | Required when the host registers no `IMongoClient`. The connection string of the MongoDB server. |
| `DatabaseName` | `string` | `msghatch` | Required. Only ASCII letters, digits, `_`, and `-`, and at most 63 characters. |
| `WriteTimeout` | `TimeSpan` | `00:00:10` | From `00:00:01` to `00:10:00`. The time that the server waits for the majority to confirm a write. |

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

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Subscriptions.Data.MongoDb](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Data.MongoDb)
- [MsgHatch.Data.EFCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.EFCore)
