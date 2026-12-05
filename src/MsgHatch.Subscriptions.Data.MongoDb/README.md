# MsgHatch.Subscriptions.Data.MongoDb

The MongoDB subscription store of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The package keeps the subscriptions in the database of `MsgHatch.Data.MongoDb`, with one store instance for each tenant key. The store creates its indexes at the first use of a database.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Data.MongoDb
```

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseMongoDbStores()
    .UseSubscriptions()
    .UseMongoDbSubscriptionStore();
```

`UseMongoDbSubscriptionStore` shares `MongoDbStoreOptions` and the `IMongoClient` with `UseMongoDbStores`: the options bind from the section `MongoDb` under the root of `AddMsgHatch`, by default `MsgHatch:MongoDb`.

## Replica set

The store needs a replica set or a sharded cluster, for example a replica set with one member. A create or an update of a subscription checks the rules 2.4.2 and 2.4.3 of the subscription domain in a transaction, and MongoDB has transactions only there. The transaction first counts the write in a guard document of the collection `MsgHatchSubscriptionGuard`, one document for each tenant, message type, and owner, so of two parallel writes of one owner, one runs again and sees the other. On a standalone server, a create or an update gives `Errors.Unavailable`, and its message says that the server must be a replica set. The reads and the delete work on each server.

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

## Version history

### 0.24.1 (2026-12-05)

- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.24.1 (D372), which writes the waiting notifications of its signal at the dispose (D467). Update the two packages together.

### 0.24.0 (2026-12-05)

- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.24.0 (D372), which releases the claimed messages that did not start at a stop of the host (D457). Update the two packages together.

### 0.22.0 (2026-12-05)

- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.22.0 (D372), which adds `CheckHealthAsync` to its inbox store and its outbox store (D441). Update the two packages together.

### 0.19.0 (2026-12-04)

- `UseMongoDbSubscriptionStore` has `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because the MongoDB driver is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.
- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.19.0 (D372), which marks its setup methods with `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400). Update the two packages together.

### 0.18.0 (2026-12-04)

- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.18.0 (D372), which keeps the response of the provider with each publish try (D409). Update the two packages together.

### 0.16.1 (2026-12-03)

- The collections `MsgHatchSubscription` and `MsgHatchSubscriptionGuard` read the primary and write with the write concern `majority`, whatever the client of the host sets (F-1).
- `ConnectionString` of the shared `MongoDbStoreOptions` is required only when the setup makes the `IMongoClient` (F-4).
- A refused permission or login gives `Errors.Rejected`, and a document that the validator of a collection refuses gives `Errors.ValidationFailed` (F-10). Before, they gave `Errors.Unavailable`.

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The store gives the subscriptions in pages in the ordinal order of the id text, and counts them for each message type and level (D377).
- Breaking: the store needs a replica set or a sharded cluster. A create or an update checks the rules 2.4.2 and 2.4.3 in a transaction with a guard document of the new collection `MsgHatchSubscriptionGuard`, so two parallel writes of one owner cannot break the rules. On a standalone server, a create or an update gives `Errors.Unavailable` (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- The store reads and writes the recipient kind `Addresses` of `MsgHatch.Subscriptions` 0.13.0 (D351). The kind stays text, and the address lists stay in the settings JSON, so the stored format does not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the MongoDB subscription store with `UseMongoDbSubscriptionStore`.
