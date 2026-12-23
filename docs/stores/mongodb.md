Part of the [MsgHatch store guide](../stores.md).

# 5. MongoDB stores

`MsgHatch.Data.MongoDb` keeps the inbox, the outbox, the state rows of the channels, and the registry settings in one MongoDB database through the official driver `MongoDB.Driver` (D121). `UseMongoDbStores(o => o.ConnectionString = "mongodb://127.0.0.1:27017")` selects them. `MsgHatch.Subscriptions.Data.MongoDb` adds the subscription store with `UseMongoDbSubscriptionStore()`.

The subscription store is in [section 5.6](subscriptions.md#56-mongodb), the registry settings store is in [section 5.7](registries.md#57-mongodb), and the tenant registry store is in [section 5.7.1](registries.md#571-mongodb).

## 5.1 Options and collections

`MongoDbStoreOptions` binds from the section `MongoDb` under the root of `AddMsgHatch`, by default `MsgHatch:MongoDb`:

| Option | Default | Rule |
|---|---|---|
| `ConnectionString` | none | Required when the host registers no `IMongoClient`, and then it must be a MongoDB connection string. The setup method makes the `IMongoClient` from it with `TryAdd`, so a client that the host registered stays (D60), and the stores do not read the connection string (F-4 of D385). |
| `DatabaseName` | `msghatch` | Required. Only ASCII letters, digits, `_`, and `-`, and at most 63 characters, because MongoDB 8.3.7 rejects a longer name (checked fact of phase 19). |
| `WriteTimeout` | `00:00:10` | From `00:00:01` to `00:10:00`. The time that the server waits for the majority of the replica set to confirm a write (`wtimeout`), for each collection of the stores, also of the subscription store (D508, D524, D536). |

| Collection | Documents | Indexes |
|---|---|---|
| `MsgHatchInbox` | One document for each received message | `UX_MsgHatchInbox_Key`, unique on `(tenant, delivery.id)`. `IX_MsgHatchInbox_Due` on `(delivery.nextTryAtUtc.t, _id)` with the filter `delivery.status: "Pending"` (D104). `IX_MsgHatchInbox_Created` on `(tenant, delivery.createdAtUtc.t, delivery.id)`. `IX_MsgHatchInbox_Finished` on `(delivery.status, delivery.finishedAtUtc.t, _id)` serves the purge (D520). |
| `MsgHatchOutbox` | One document for each outgoing message | `UX_MsgHatchOutbox_Id`, unique on `delivery.id`. `IX_MsgHatchOutbox_Due` on `(channel, delivery.nextTryAtUtc.t, _id)` with the filter `delivery.status: "Pending"`. `IX_MsgHatchOutbox_Created`, `IX_MsgHatchOutbox_Target` on `(tenant, target.kind, target.id, delivery.createdAtUtc.t)`, and `IX_MsgHatchOutbox_Source` on `sourceMessageId`. `IX_MsgHatchOutbox_Finished` on `(delivery.status, delivery.finishedAtUtc.t, _id)` serves the purge (D520). |
| `MsgHatchChannelState` | One document for each state row, with the ObjectId of `SinceUtc` as `_id`, and `channel`, `version`, `kind`, `sinceUtc`, `previousKind`, `previousDurationMs` (a 64-bit integer), `reason`, `nextCheckAtUtc`, `errorCode`, `errorName`, and `note` (D277) | `UX_MsgHatchChannelState_Version`, unique on `(channel, version)` |
| `MsgHatchChannelEntry`, `MsgHatchMessageTypeEntry` | One document for each registry entry, with the name as `_id` (section 4.20 of the design) | Only `_id` |
| `MsgHatchTenantEntry` | One document for each tenant of the tenant registry, with the tenant id as `_id` ([section 1.12](registries.md#112-rules-for-each-store)) | Only `_id` |
| `msghatch_signals` | One document for each notification of the dispatch signal of section 5.9, with `topic`, `sender`, and `createdAtUtc` as a BSON date (D304) | `IX_msghatch_signals_Created` on `createdAtUtc`, a TTL index of one minute |

- A store creates the indexes of its collection before its first operation, one time for each database in the process. The creation is idempotent, so two processes can do it at the same time. A failed creation is tried again at the next operation.
- A collection that a person drops while the process runs comes back at the next write with only the index `_id_`. It gets its indexes again at the next start of the process (F-9 of D385). MongoDB 8.3.7 gives no error, also no `NamespaceNotFound`, for a find, an update, a delete, an aggregation, a count, or an insert on a dropped collection, so the store cannot see the drop (checked fact of phase 65).
- Each collection reads the primary and writes with the write concern `majority` and the `WriteTimeout` as `wtimeout`, whatever the client of the host sets (F-1 of D385, D536). So a claim reads the state of the last write, and an update gives its counts. A write that the majority does not confirm in the `WriteTimeout` gives a write concern error, and the server can keep such a write on the primary. With the write concern `w: 0`, the driver 3.14.1 throws `NotSupportedException` at a read of `MatchedCount` or `DeletedCount` (checked fact of phase 65).
- The claim index has `_id` as its last key. On MongoDB 8.3.7, a claim with the index on `(channel, delivery.nextTryAtUtc.t)` only has a `SORT` stage that reads each due document, and with `_id` as the last key, the plan stops after the `LIMIT` with no sort (checked fact of phase 19).
- The purge index has `_id` as its last key too. On MongoDB 8.3.7 with 1,000 finished documents, the find of the purge has the stages `LIMIT`, `PROJECTION_DEFAULT`, and `SORT_MERGE` of 3 `IXSCAN` stages of the purge index, one for each final status, with no `FETCH`, no `SORT`, and no `COLLSCAN`. With the index on `(delivery.status, delivery.finishedAtUtc.t)` only, the plan has a `SORT` stage after a `FETCH` (checked fact of phase 80).
- No collection keeps a schema version of the store. Each message document has `schemaVersion` and `contentVersion`, and each index has a name, so a later version can change an index by its name.

## 5.2 Message format

`AddAsync` writes the whole message with `MsgHatchJson`, and converts that JSON document into one BSON document with the same names (D184):

- An object becomes a BSON document, an array a BSON array, and a string, a boolean, or null its BSON value. So the event, the envelope, and the route trace with its `$type` stay sub-documents that a person can read and edit in the tools of MongoDB.
- A number becomes a 32-bit or a 64-bit integer when it is one, and else a `Decimal128` with the digits of its text, so `19.90` comes back as `19.90`. A number with more than 34 significant digits gives `FailureTypes.SerializationFailed`, because `Decimal128.TryParse` does not round it (checked fact of phase 19).
- Each time of the delivery state, of a publish try, of a channel state, of a registry entry, and of a subscription is the sub-document `{ d, t }` (D185). `d` is the BSON date cut to the millisecond, for the tools, the date operators, and a TTL index. `t` is the number of UTC ticks of 100 nanoseconds, the exact time. Each filter, sort, and index uses `t`, and a read takes `t` only. A person who edits a time changes `t`.
- `_id` is an ObjectId with the creation time of the message, in seconds, and the counter of the driver (D187). A store never reads the clock ([section 1.6](rules.md#16-time-errors-and-test-data)), so the time of the ObjectId comes from `CreatedAtUtc`. The counter increases in each process, so the ObjectIds of the adds of one process in a row increase.
- The stores register no BSON class map and no serializer, so they do not change the BSON setup of the host.

An outgoing message with one failed try, in the shell syntax of MongoDB:

```js
{
  _id: ObjectId("..."),
  schemaVersion: 1,
  delivery: {
    id: "7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31", status: "Pending", tryCount: 1, maxTryCount: 8,
    createdAtUtc: { d: ISODate("2026-10-31T08:00:00Z"), t: NumberLong("639290304000000000") },
    lastTryAtUtc: { d: ISODate("2026-10-31T08:00:01Z"), t: NumberLong("639290304010000000") },
    nextTryAtUtc: { d: ISODate("2026-10-31T08:00:06Z"), t: NumberLong("639290304060000000") },
    leaseUntilUtc: null, expiresAtUtc: null, lastError: "RateLimited: Maximum sending rate exceeded.",
    claimCount: 1, finishedAtUtc: null
  },
  sourceMessageId: "0b6c1f7e-2a44-4d8e-9a3b-61c0f5e2d7a9", tenant: null, type: "OrderShipped", channel: "Email",
  target: { kind: "User", id: "1" }, contentType: "Email:OrderShippedEmail", contentVersion: 1, flags: NumberLong("0"),
  traceParent: "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  trace: { $type: "Trace:Subscription@1", target: "ScopeUser", ... },
  envelope: { to: "client1@example.com", subject: "Order 1001 is shipped", ... },
  tries: [
    {
      tryNumber: 1,
      startedAtUtc: { d: ISODate("2026-10-31T08:00:00Z"), t: NumberLong("639290304000000000") },
      finishedAtUtc: { d: ISODate("2026-10-31T08:00:01Z"), t: NumberLong("639290304010000000") },
      outcome: "TransientError", providerMessageId: null, providerResponse: null, errorCode: 429,
      errorName: "RateLimited", errorMessage: "Maximum sending rate exceeded."
    }
  ]
}
```

`delivery.claimCount` is a 32-bit integer (D515). An add writes the count of the message, 0 for a new message. A read of a document with no such field gives `FailureTypes.SerializationFailed`, as a document with no `delivery.tryCount` does (D602).

`delivery.finishedAtUtc` is the finish time of a document with a final status, as `{ d, t }`: `lastTryAtUtc`, or `createdAtUtc` for a message with no try, as `DeliveryState.FinishedAtUtc()` gives it. It is null for a pending document (D507, D520). It is a field of the store only: `MsgHatchJson` does not write it, and a read of a message ignores it. Each write of a status writes it: an add from the state of the message, a recorded try, a complete, a fail, a cancel, the set-aside of a claim, and a retry.

To read a message, the store converts the BSON document back into the JSON document of `MsgHatchJson`, with no `_id` and no `tries`. A sub-document with only `d` as a date and `t` as a 64-bit integer becomes the ISO 8601 text of `t`. JSON has no BSON date, so a sub-document from JSON never has this shape. A value of a BSON type that JSON does not have, for example an ObjectId that a person wrote into an event, gives `FailureTypes.SerializationFailed` for that document only.

## 5.3 Publish tries

`RecordTryAsync` is one `updateOne` (D27):

```js
db.MsgHatchOutbox.updateOne(
  { "delivery.id": id, "delivery.tryCount": tryNumber - 1 },
  { $push: { tries: publishTry }, $set: { "delivery.status": status, "delivery.tryCount": tryNumber, ... } })
```

- No matched document means that the try is already recorded, or that the message is not stored. Only then a count reads whether the id is stored, and an id that is not stored gives `FailureTypes.NotFound`.
- The `$set` of a recorded try also writes `delivery.finishedAtUtc`: the finish time of the try for a final status, and null for the status `Pending` (D520). `CompleteAsync` and `FailAsync` of the inbox do the same with the time of the try.
- The cancel of outgoing messages is one `updateMany` with an aggregation pipeline. `$concatArrays` appends the cancelled try with the try number `{ $add: ["$delivery.tryCount", 1] }`, so each document gets its next try number in the same update. Each value of the try is in `$literal`, so a text that starts with `$` stays a text. The time of the cancel is `lastTryAtUtc` and `finishedAtUtc`.
- The cancel of received messages records no try. It is one `updateMany` with an aggregation pipeline that writes `{ $ifNull: ["$delivery.lastTryAtUtc", "$delivery.createdAtUtc"] }` into `delivery.finishedAtUtc` (D520).

## 5.4 Claim pattern

The claim is a loop of `findOneAndUpdate` calls, one for each message, until `maxCount` messages or no due message (D121):

```js
db.MsgHatchOutbox.findOneAndUpdate(
  { "delivery.status": "Pending", channel: channel, "delivery.nextTryAtUtc.t": { $lte: nowTicks } },
  { $set: { "delivery.nextTryAtUtc": leaseEnd, "delivery.leaseUntilUtc": leaseEnd }, $inc: { "delivery.claimCount": 1 } },
  { sort: { "delivery.nextTryAtUtc.t": 1, _id: 1 }, returnDocument: "after", projection: { tries: 0 } })
```

1. The outbox claim first reads the latest state document of its channel. With a down document, it claims nothing, and returns its down state as `ClaimResult.Down` (D106).
2. Each call takes the due message with the earliest due time, and of these the one with the lowest `_id` (D144, D187). It sets the due time and the lease end to the end of the lease (D103), and adds 1 to `delivery.claimCount` (D515). `$inc` makes the field with the value 1 in a document with no such field, and `returnDocument: "after"` gives the document with the new count. Each call is atomic, so two parallel claims get different messages. The outbox claim reads no `tries`, because the claim does not use the history of the tries (F-11 of D385).
3. A stop between two calls leaves only the messages that the store already claimed leased, so no message waits for more than one lease.
4. A claimed document that the code cannot read stays out of the result. A transient error, for example a newer version, keeps it leased for a newer instance. A permanent error sets the status `Failed`, ends the lease, and writes `{ErrorName}: {message}` into `lastError`, with one pipeline update that gives `delivery.finishedAtUtc` the value `$ifNull` of `lastTryAtUtc` and `createdAtUtc` (D520).
5. When the claim takes fewer than `maxCount` documents, a query reads the earliest due time of the pending documents as `NextDueAtUtc`. Else `NextDueAtUtc` is now.
6. A claim that ends with an exception other than a cancel gives its documents back before `RunAsync` maps the exception (D537). This is the case for a write concern error of a call, and for an error of the read of the next due time. The give-back is one `updateMany` with the token of the call. Its filter has the scope, the status `Pending`, `delivery.nextTryAtUtc.t` and `delivery.leaseUntilUtc` equal to the lease end of the claim, and `_id` not in the ids that item 4 kept for a newer instance. It sets `delivery.nextTryAtUtc` to the time of the claim, sets `delivery.leaseUntilUtc` to null, and adds -1 to `delivery.claimCount`. The term on `delivery.nextTryAtUtc.t` lets the due index seek, because no index has the lease end. An error of this update changes nothing: the claim gives its first exception. A cancel of the token gives nothing back, so the documents keep their lease and their count, as after a stop of the process.

A release (D457) is one unordered `bulkWrite` with one `updateOne` for each message with a lease end. Its filter has the key of the message and the lease end, as the filter of `CompleteAsync`. Its update also has `$inc: { "delivery.claimCount": -1 }` (D515). The count is the number of the changed documents.

The retry of the delivery management is one `updateMany` with an aggregation pipeline. It sets `delivery.claimCount` to `$delivery.tryCount` for a failed document, and keeps the count of a pending document (D515, D602). It sets `delivery.finishedAtUtc` to null (D520).

A state row is one `insertOne`, and a duplicate key of the unique index means that another caller added the version first. So no change needs a transaction, also on a server with no replica set (D277). `TryStartChannelCheckAsync` is one `updateOne` of the latest version with the condition `nextCheckAtUtc.t <= now`. The collection `MsgHatchChannelDown` of an earlier phase stays unused.

## 5.5 Two parts and the tenant field

- `MongoDbInboxStore` and `MongoDbOutboxStore` are the dispatch stores. `For(key)` gives the tenant store of a key.
- The tenant is the field `tenant`, with null for no tenant. A unique index treats null as one value, so the store needs no empty text for no tenant.
- `AddAsync` is one unordered `insertMany` with no transaction, which skips each document whose key is stored (D186). So a second add of a key changes nothing, also from a parallel caller, and the stores work on a server with no replica set. A server failure can store a part of a batch. The next add of the same messages adds the rest.
- A query is one `find` with the filters, the sort `delivery.createdAtUtc.t` descending and `delivery.id` descending (D112), and a projection with no content. A limit below 1 gives `FailureTypes.ValidationFailed`, because MongoDB reads each document for the limit 0 (D385). A retry is one `updateMany` with a pipeline that gives a failed message new tries with `$cond` (D111).
- A purge reads the ids of up to `maxCount` finished documents with one `find` through the purge index: the 3 final statuses, `delivery.finishedAtUtc.t` below the ticks of the limit, the sort `delivery.finishedAtUtc.t` and then `_id`, and the projection `_id`. Then it deletes the documents of these ids that are still finished (D128, D520). The stores have no step for the data of a version before 1.0.0, because the owner wipes that data before the release (D520). A count is one aggregation with `$group` by the message type, the channel, the status, and the test flag, and `$min` of the due time of the pending documents (D164).

## 5.8 Connections, errors, and limits

- The stores share one `IMongoClient`, which pools the connections, so they are thread-safe singletons (D130).
- The stores need MongoDB 5.0 or later (F-10 of D385).
- A refused permission or login gives `FailureTypes.Rejected`: the codes 13 (`Unauthorized`) and 18 (`AuthenticationFailed`), and a `MongoAuthenticationException`. A document that the validator of a collection refuses, the code 121 (`DocumentValidationFailure`), gives `FailureTypes.ValidationFailed`. The dispatcher does not try these errors again (F-10 of D385).
- Each other server failure gives `FailureTypes.Unavailable`, also a server that the driver cannot select in its timeout. With the default settings of the driver, each failed login gives `FailureTypes.Rejected`. With a `serverSelectionTimeoutMS` below the heartbeat interval of the driver, 10 seconds by default, a failed login after the first can come as that timeout, which has no login error inside, so it gives `FailureTypes.Unavailable` (checked fact of phase 65). A field with another BSON type, a missing field, an invalid name, or invalid JSON gives `FailureTypes.SerializationFailed`. A cancelled token gives `FailureTypes.OperationCancelled`.
- A write concern error gives `FailureTypes.Unavailable` with the name of the exception and its code, for example `MongoWriteConcernException (64)` (D490, D536). The code comes from the `writeConcernError` of the reply, because the `Code` of a `MongoWriteConcernException` is -1. An add, a record of a try, and a complete are safe to repeat. A claim that ends with such an exception gives its documents back (D537). The local server refused the fail point `failCommand`, so no integration test covers a write concern error, and the unit tests with a doubled collection are the proof (D524).
- The message and registry stores use no transaction and no change stream, so they work on a server with no replica set. The subscription store of [section 5.6](subscriptions.md#56-mongodb) and the dispatch signal of section 5.9 need a replica set. The integration tests run on MongoDB 8.3.7: on the server of `appsettings.Local.json`, for example the local container dev-mongo, a replica set with one member, or else in a container of the image `mongo:8.3` through Testcontainers, also as a replica set with one member (D183).

## 5.9 Dispatch signal

`UseMongoDbDispatchSignal()` selects `MongoDbDispatchSignal`, which wakes the dispatch loops of each host that uses the same database, also on another machine (D303). Section 4.9 of the design describes it.

- One change stream on the database of the stores sees each insert into `MsgHatchInbox`, `MsgHatchOutbox`, and `msghatch_signals`. A filter of the server gives only the inserts, and only the fields `ns.coll`, `fullDocument.channel`, and `fullDocument.topic`. The stores keep each tenant in the same database (section 5.5), so the watch sees the messages of each tenant.
- The signal adds a topic only for the name of the inbox topic or of the topic of a valid channel, with the check of the RabbitMQ and PostgreSQL signals (F-8 of D385). So a foreign document in `msghatch_signals` wakes no wait, and an outbox document with a channel name that is not valid does not end the watch.
- `NotifyAsync` inserts the topic into `msghatch_signals` in the background (D304). The TTL index deletes a document about one minute later, so the collection stays small.
- A change stream needs a replica set, for example a replica set with one member. The message and registry stores work with no replica set.
- The signal has no options. It uses the `IMongoClient` and the `DatabaseName` of `UseMongoDbStores`, so the startup validation fails with no `UseMongoDbStores`.
