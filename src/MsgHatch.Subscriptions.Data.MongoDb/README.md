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

## Options

The options are `MongoDbStoreOptions` of `MsgHatch.Data.MongoDb`:

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "MongoDb": {
      "ConnectionString": "mongodb://127.0.0.1:27017",
      "DatabaseName": "msghatch"
    }
  }
}
```

## Version history

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The store gives the subscriptions in pages in the ordinal order of the id text, and counts them for each message type and level (D377).

### 0.13.0 (2026-12-02)

- The store reads and writes the recipient kind `Addresses` of `MsgHatch.Subscriptions` 0.13.0 (D351). The kind stays text, and the address lists stay in the settings JSON, so the stored format does not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the MongoDB subscription store with `UseMongoDbSubscriptionStore`.
