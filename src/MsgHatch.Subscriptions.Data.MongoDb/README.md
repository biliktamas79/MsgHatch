# MsgHatch.Subscriptions.Data.MongoDb

The MongoDB subscription store of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The package keeps the subscriptions in the database of `MsgHatch.Data.MongoDb`, with one store instance for each tenant key. The store creates its indexes at the first use of a database.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Data.MongoDb
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseMongoDbStores()
    .UseSubscriptions()
    .UseMongoDbSubscriptionStore();
```

`UseMongoDbSubscriptionStore` shares `MongoDbStoreOptions` and the `IMongoClient` with `UseMongoDbStores`: the options bind from the section `MongoDb` under the root of `AddMsgHatch`, by default `MsgHatch:MongoDb`.

## Replica set

The store needs a replica set or a sharded cluster, for example a replica set with one member. A create or an update of a subscription checks the rules 2.4.2 and 2.4.3 of the subscription domain in a transaction, and MongoDB has transactions only there. The transaction first counts the write in a guard document of the collection `MsgHatchSubscriptionGuard`, one document for each tenant, message type, and owner, so of two parallel writes of one owner, one runs again and sees the other. On a standalone server, a create or an update gives `FailureTypes.Unavailable`, and its message says that the server must be a replica set. The reads and the delete work on each server.

The transaction commits with the write concern `majority` and the `WriteTimeout` of `MongoDbStoreOptions`, because a write in a transaction ignores the write concern of its collection. The driver tries a commit with an unknown result again for up to 120 seconds, and each try waits at most the `WriteTimeout`. So a create or an update can take up to 120 seconds when the majority is not available. The token of the call ends it sooner.

## Options

The options are `MongoDbStoreOptions` of `MsgHatch.Data.MongoDb`:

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
- [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions)
- [MsgHatch.Data.MongoDb](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.MongoDb)
