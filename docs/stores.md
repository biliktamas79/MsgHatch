# MsgHatch stores

This guide explains how the library stores keep the inbox, the outbox, the subscriptions, and the registry settings, and what a store for another storage must do. It covers the JSON file stores, the SQLite stores, the EF Core stores, and the MongoDB stores. Section 7 covers the attachment files of the emails.

The design is the source of each rule. [Section 4.5](design/4.05-persistence.md) has the persistence rules, [section 4.6](design/4.06-contracts.md) has the contract rules, and [section 4.13](design/4.13-contract-versioning.md) has the versioning rules. This guide puts these rules together for each storage kind, and names the decision of each rule, for example D26.

## 1. Rules for each store

### 1.1 Two parts on one storage

A store has two parts (D127):

| Part | Interfaces | Lifetime | Scope of its data |
|---|---|---|---|
| Tenant store | `IInboxStore`, `IOutboxStore` | One view for each `TenantKey` | The messages of one tenant |
| Dispatch store | The roles of the inbox or the outbox (D551) | One thread-safe singleton | The messages of all tenants |

- The library store class implements the dispatch store. Its method `For(TenantKey key)` gives the tenant store of one key.
- The tenant store is a small view that keeps its key. It reads and writes only the messages of its tenant.
- The setup method registers the tenant store with `KeyedService.AnyKey` through `For(key)`, and the unkeyed tenant store for `TenantKey.None` (D126).
- So the two parts share one storage, one lock or connection pool, and one schema setup.

The dispatch store has one interface for each role (D551). Each role is required: a store of the inbox implements the 3 roles of its side, and a store of the outbox implements the 4 roles of its side.

| Role | Inbox | Outbox | Members |
|---|---|---|---|
| Dispatch | `IInboxDispatchStore` | `IOutboxDispatchStore` | `ClaimDueAsync` and `ReleaseAsync` (section 1.5), `CompleteAsync` and `FailAsync` of the inbox, and `RecordTryAsync` of the outbox (section 1.4) |
| Housekeeping | `IInboxHousekeepingStore` | `IOutboxHousekeepingStore` | `DeleteTestDataAsync` (section 1.6) and `PurgeAsync` (section 1.7) |
| Channel state | none | `IChannelStateStore` | The state rows of the channels (section 1.10), and `CountAsync` of all tenants (section 1.7) |
| Health | `IStoreHealthCheck` | `IStoreHealthCheck` | `CheckHealthAsync` (section 1.13) |

- `UseInboxDispatchStore<TStore>()` and `UseOutboxDispatchStore<TStore>()` constrain `TStore` to each role of its side. A factory overload, and a function of `UseStorageForEachTenant`, gives the dispatch role. The setup tests the instance of the factory before its wrappers, and a missing role throws `InvalidOperationException` at the first resolve, with the names of the missing roles. With a storage for each tenant, the composite tests the store of each key at the first resolve of that key (D566).
- The setup registers one singleton for each role interface of a side, so the roles share one wrapped instance. `IStoreHealthCheck` gets no registration, because both sides share it: each store check casts the registered dispatch store of its side.
- The library takes the role that it uses. For example, the purge of the delivery commands takes the housekeeping role, and the outbox loop takes the dispatch role and the channel state role.
- No role of D551 gets a member in 1.x. A role that a 1.x version adds is a new interface (D552). The setup finds the new role with a type test on the instance that the factory gives, before its wrappers, because each wrapper implements each role of D551. A store with no new role keeps working: the feature of the role is off, or its setup method fails the startup validation, as the role says. The new role gets its own logging wrapper, which the setup adds only when the store has the role.

### 1.2 The tenant field

Each stored message keeps its tenant in a field of its own (D114):

- The tenant store of a key reads and writes only the messages of its tenant.
- A message with another tenant than the key of the tenant store gives `FailureTypes.ValidationFailed`, and the store adds nothing of the batch.
- The dispatch store claims the messages of all tenants. Each claimed message keeps its tenant.
- The key of a received message is its tenant and its id, because each caller gives the message id. Two tenants can give the same id.
- The id of an outgoing message is unique, because `DeterministicId` uses the tenant (section 4.8).

### 1.3 The message format

A store writes and reads whole messages with `MsgHatchJson` (D143):

- `MsgHatchJson` writes a whole `ReceivedMessage` or `OutgoingMessage` as one JSON document. It uses camelCase names and enum values as strings (D23), and it writes null values.
- It reads the document back as the closed type of the content type and version, for example `OutgoingMessage<EmailMessage>`. The registry `IContentTypeRegistry` gives that type.
- It writes a route trace with the discriminator property `$type`, for example `"$type": "Trace:Subscription@1"`.
- A store serializes one time, with the serializer of its storage. The pipeline does not serialize (section 4.11 of the design).

### 1.4 The publish tries

An outgoing message keeps the full history of its publish tries (D27):

- `RecordTryAsync` adds the try, sets `TryCount`, `LastTryAtUtc`, `LastError`, and the status, and ends the lease, in one atomic operation.
- `PublishTry.StatusAfter(nextTryAtUtc)` gives the status, and `PublishTry.ErrorText()` gives the text of `LastError`. So each store uses one rule.
- `RecordTryAsync` changes nothing when the stored `TryCount` is not the try number minus 1. So a dispatcher can repeat the call after a store failure, and a try is never recorded two times.
- Each try has `providerMessageId` and `providerResponse`, the text of the reply of the provider for a success, or null (D409). A store writes both in each try, also as null. `MsgHatchJson.DeserializeTries` reads a try with no `providerResponse` as null, so the tries of an earlier version read with no change, and the stored format keeps its version.
- A received message has no tries. `CompleteAsync` and `FailAsync` add 1 to its `TryCount` (D29).
- No record changes `ClaimCount` of a message: not `RecordTryAsync`, `CompleteAsync`, `FailAsync`, or a cancel (D515). Only the claim, the release, and the retry of a failed message write the count (sections 1.5 and 1.7).
- `CompleteAsync` and `FailAsync` change a received message only when its stored `LeaseUntilUtc` equals the `LeaseUntilUtc` of the message that the caller gives, in the same atomic operation (D373). Otherwise they change nothing, and give `FailureTypes.Conflict`, or `FailureTypes.NotFound` for a message that is not stored. So after a lost lease, a late result of the first processor never changes the message of the second claim. A store keeps the lease end exactly as its claim gives it back: the file store in the JSON of the file, SQLite as text, EF Core in the column `LeaseUntilUtc`, and MongoDB in `delivery.leaseUntilUtc.t`. A store of another storage compares the value that its claim returns.

### 1.5 The claim

The dispatch loops claim the due messages (D103, D144):

- `ClaimDueAsync` claims only pending messages with `NextTryAtUtc` at or before `nowUtc`.
- It sets `NextTryAtUtc` and `LeaseUntilUtc` to `nowUtc + lease`. So no other claim takes the message before the end of the lease.
- It adds 1 to `ClaimCount` of each message that it claims, in the same atomic operation, and gives the message with the new count (D515). The count is the number of the claims of the message that no release gave back. It must rise in the operation of the claim, because a process that stops after the claim writes nothing more.
- The dispatch work reads the count for the claim limit (D514). A message with more than 5 claims with no recorded try, `ClaimCount - TryCount > 5`, gets no send and no pipeline run. The outbox work records a final try with `FailureTypes.TooManyClaims`, and the inbox work fails the message with the same error type. A store does not check the limit.
- It takes the messages in the order of `NextTryAtUtc`. Messages with the same `NextTryAtUtc` come in the order of their add.
- It is atomic between concurrent dispatchers, also in other processes.
- `ClaimResult.NextDueAtUtc` is the earliest `NextTryAtUtc` of the pending messages after the claim, with the lease ends of the claimed messages. It is null when no message is pending.
- The outbox claim takes only the messages of one channel (D104). For a channel with a down state, it claims nothing, and returns the down state (D106).
- `ReleaseAsync` gives back the claimed messages that the dispatch loop or the dispatch work did not start (D457, D516). For each given message whose stored lease end equals the lease end of the given message, as in `CompleteAsync` (D373), one atomic operation sets `NextTryAtUtc` to `nowUtc` and `LeaseUntilUtc` to null, and subtracts 1 from `ClaimCount`, so a claim that did not start does not count for the claim limit (D515). It adds no try, and keeps the try count, the last try time, the last error, and the status. `DeliveryState.ReleasedAt` gives this state, or null for a message that the release must not change. The result is the number of the released messages. A message with no lease end, with another lease end, or that is not stored is not released, and gives no error.

### 1.6 Time, errors, and test data

- A store never reads the clock. The library gives each time to the store, for example `nowUtc` to `ClaimDueAsync` (section 4.14).
- A store returns a `Failure` for each expected failure, and does not throw (section 4.12). A busy or missing storage gives `FailureTypes.Unavailable`. A record that the code cannot read gives `FailureTypes.SerializationFailed`.
- The message of an error that a store makes from an exception is the name of the exception type, and then the code of the provider in parentheses, for example `SqlException (1205)`, `PostgresException (40001)`, `SqliteException (5)`, or `MongoCommandException (11600)` (D490). The file store writes its fixed sentence of the cause first, and then the name and the `HResult`, for example `A file operation of the file store failed. IOException (0x80070020)`. An exception with no code gives only the name. A `JsonException` of a stored value gives the name and its position in place of a code, for example `JsonReaderException (line 0, byte 14)`, with the numbers in the invariant culture, and a `JsonException` with no position gives only the name (D498). The message has the position only when the exception comes from a read of the stored bytes themselves, for example a syntax error of a file or of a JSON column. A read of a parsed part gives only the name, because its position counts from the start of the part: the event, the envelope, or the route trace of a message, the object of a state row file or a registry file after the read of its version, and the settings of a subscription (D529). So a content of a SQL store that is not JSON gives `JsonException` with no position, because the store puts it into its document as a JSON string. `MsgHatchJson` gives the same text for the JSON of a message, so `LastError` of a message that is not JSON holds no part of the stored value. The message never holds the text of the exception, because the text of a provider can hold the value of a key or a full file path, and the inbox stores the message of an error in `LastError`. `Failure.Exception` keeps the exception, so the log has the full text. An `InvalidDataException` of a stored format version keeps its message, because the library throws it with its own text. A message of the file stores names a file by its path inside the store: the path relative to the root folder of the store, with `/` between its parts on each operating system, for example `registry/tenants/north.json` (D499). It never holds the root folder or a folder above it, and a path that is not under the root folder gives only the file name. The one exception is the health check message of a missing root folder, which names the folder of `RootPath` for the log record of the events 1213 and 1317 (D499). A file with invalid JSON gives one form for each read: "The file store cannot read the JSON of the file {file}. Correct the file, or move it out of the folder of the store.", and then the type and the position of the JSON error (D498, D503). A store for another storage obeys the same rule.
- The SQLite, EF Core, and MongoDB stores keep the `MessageFlags` of each record as a signed 64-bit integer. A query finds a test message by its bit, for example `(Flags & 1) <> 0`, so a new member of `MessageFlags` needs no migration of a store (D375). The file store keeps the names of the flags in the JSON of a file, and the test messages in their own folder. `DeleteTestDataAsync` deletes each message with `MessageFlags.Test` of all tenants, with its tries, and keeps each other message (D82).

### 1.7 Delivery management

The delivery management of section 4.19 of the design uses these members of the tenant stores and the dispatch stores (D108):

- `QueryAsync` of a tenant store gives a page of summaries of the messages of its tenant, newest first: `CreatedAtUtc` descending, then `Id` descending (D112). An id compares as `Guid.CompareTo`, which is the order of its text in the format `D`. A summary has no content, so a SQL store reads only columns.
- `GetAsync` gives the whole message of its tenant, and for the outbox all its tries in the order of their numbers. An unknown id, or an id of another tenant, gives null.
- `RetryAsync` and `CancelAsync` change only the messages of its tenant, each in one atomic operation, and return the number of changed messages. The rules are in `DeliveryState.RetriedAt` and `DeliveryState.CancelledAt` (D110, D111). A retry sets `ClaimCount` of a failed message to its `TryCount`, so the message gets its 5 claims with no recorded try again, and keeps the count of a pending message (D515). The cancel of an outgoing message records the try of `PublishTry.Cancel` with the next try number, and keeps `LastError`.
- `CountAsync` of a tenant store counts only its tenant.

- `PurgeAsync` deletes up to `maxCount` finished messages of all tenants, with their tries (D128). A finished message has the status `Done`, `Failed`, or `Cancelled`, and its finish time is `LastTryAtUtc`, or `CreatedAtUtc` for a message with no try. Each library store deletes the oldest messages first, and the EF Core stores do this for each status, one status after the other (D521). A purge also deletes what records the key of a message, so a purged id is a new message when it comes again.
- `IChannelStateStore.CountAsync` counts the messages of all tenants that match a `TrafficQuery`: one `MessageCount` for each message type, channel, status, and test flag (D164). `CreatedFromUtc` is included, and `CreatedToUtc` is not. With `IncludeTest` false, it gives no row of the test messages. `OldestDueAtUtc` is set only in a row of the status `Pending`.
- A store that reads the messages into memory can use `InboxQuery.Matches`, `OutboxQuery.Matches`, `TrafficQuery.Matches`, `MessagePage.Of`, `DeliveryState.FinishedBefore`, and `MessageCount.Of`, so it follows the same rules as the library stores. `MsgHatchJson.DeserializeTries` reads the JSON array of the tries.
- A store builds each record that it returns, for example `DeliveryState`, `PublishTry`, `OutgoingMessageSummary`, `ReceivedMessageSummary`, `MessageCount`, `ChannelState`, and `TenantEntry`, with an object initializer (D548). Each member with no default is `required`, so a store sets each such member, also with the value null. A later version adds a member as an `init` property with a default, and breaks no store.

### 1.8 Versioning

Each persisted contract is backward compatible and has a version number (D24, section 4.13):

| Version | Owner | Where the store keeps it |
|---|---|---|
| `SchemaVersion` of a message | The library | In each message document |
| The schema version of a store | The library | A file or a table of the store, for example `MsgHatchSchema` |
| `ContentVersion` of an event or a payload | The consumer | In each message document |
| `SettingsVersion` of the channel settings of a subscription | The channel package | In each subscription record (D77) |
| The version of a route trace | The router package | In the discriminator, for example `Trace:Subscription@1` (D98) |

- A store reads an old version as the old closed type. The library upgrades it after the claim, and does not write the upgraded record back.
- A version that is newer than the code gives `FailureTypes.UnsupportedVersion`. This error is transient, so a newer instance reads the record during a rolling deployment.
- A person can edit a stored record. The edit must obey the same rules. An invalid edit fails at read time with `FailureTypes.SerializationFailed`.
- A new optional property of a message comes with no new `SchemaVersion`, for example `providerResponse` of a try (D409). `claimCount` of the delivery state (D515) is required: each stored format starts at the version 1 with the release 1.0.0, so a stored message with no `claimCount` gives `FailureTypes.SerializationFailed`, as a message with no `tryCount` does (D602).
- A golden-file test keeps one JSON sample for each released version of each persisted type. `tests/MsgHatch.Tests.Unit/Samples/` holds the samples of the library, and `tests/ExampleApp.Tests.Unit/Samples/` shows the same pattern for consumer types.

### 1.9 Registry settings

A registry settings store keeps the stored settings of the channels and the message types on top of the code (D118, section 4.20 of the design):

- The settings belong to the whole system, not to a tenant (D114). So the store has no tenant field and no `For(TenantKey key)`.
- An entry is a `ChannelEntry` or a `MessageTypeEntry`. A save writes the entry only when the stored revision is `entry.Revision - 1`, and a missing entry has the revision 0. Else it gives `FailureTypes.Conflict` (D79). The library writer gives each entry its revision and its `LastModifiedAtUtc`.
- A delete of an unknown entry succeeds. After a delete, a new entry starts at the revision 1 again.
- `GetEntriesAsync` gives each list in the ordinal order of the names, so that each store gives the same result.
- `DisabledChannels` round-trips in its order. A channel entry and a message type entry with the same name are two entries.
- `StoredRegistry` reads all entries when the container creates it and after each `RegistryOptions.RefreshInterval`. A read error keeps its last snapshot. So a store gives `FailureTypes.SerializationFailed` for an entry that a person changed into an invalid value, and does not skip it.

### 1.10 Channel states

The channel state role `IChannelStateStore` of the outbox dispatch store keeps the state of each channel as insert-only `ChannelState` rows (D106, D277, D551):

- A row is `Up`, or `Down` with the reason, `NextCheckAtUtc`, the error code, the error name, and the note. A channel with no row is up. The latest row is the current state.
- Each row has `Version`: 1 for the first row of the channel, and the version of the latest row plus 1. The store keeps a unique key on the channel and the version.
- Each row has `PreviousKind` and `PreviousDuration`: the kind of the previous row, and the time since its `SinceUtc` in whole milliseconds, 0 for a negative difference. Both are null for the version 1. So the up time of a period is the sum of `PreviousDurationMs` of the rows with `PreviousKind = 'Up'`, plus the open time of an up latest row.
- `SetChannelDownAsync` and `SetChannelUpAsync` read the latest row, and insert the row of `ChannelState.AfterDown` or `ChannelState.AfterUp`, or nothing when the state does not change. `SetChannelUpAsync` has the parameter `upAtUtc`, because a store reads no clock.
- A change is one insert, so no store needs a transaction. When another caller added the same version first, the insert adds nothing, and the store reads the latest row again. `ChannelState.Change` and `ChangeAsync` do these tries, at most three, and then give `FailureTypes.Conflict`.
- `TryStartChannelCheckAsync` updates only `NextCheckAtUtc` of the latest row. A store never changes another value of a row, and keeps all rows.
- `GetChannelStatesAsync(fromUtc)` gives the rows at or after `fromUtc` and the row of each channel that was current at `fromUtc`, newest first: by `SinceUtc`, then by the ordinal order of the channel names, then by the version. `ChannelState.NewestFirst` gives this order for a store that reads the rows into memory.

### 1.11 A storage for each tenant

A host can keep one storage for each tenant, for example one SQLite file for each tenant (D125). The setup methods of one shared storage do not change.

- A setup method selects the tenant source, for example `UseTenantSource<TTenantSource>()` for a source of the host (D393). With no selected source, the startup validation fails. `GetTenantsAsync` gives each tenant that has its own storage, in the order of the turns of the claims. A tenant that the source does not give gets no claim, and a management route with that `tenantId` gives 404 (D370), so the source must give each tenant that has messages. A management route asks `ContainsAsync` for one tenant. Its default reads the whole list, so a source that reads a store overrides it with a query of one tenant.
- The storage package registers one store instance for each key, on the storage of that key. The key `TenantKey.None` uses the system storage: the messages with no tenant, the state rows of the channels, and the registry settings.
- The package calls `UseStorageForEachTenant` with four functions: the inbox tenant store, the inbox dispatch store, the outbox tenant store, and the outbox dispatch store of one key. The core then registers the dispatch composites `TenantInboxDispatchStore` and `TenantOutboxDispatchStore`. A tenant store needs no composite, because it uses only the storage of its key.

A claim of a composite:

1. Reads the tenants from the tenant source. An error of the source fails the claim.
2. Claims from the store of `TenantKey.None`. With a down state of the channel there, it claims nothing more, and returns that state (D106). An error of this store fails the claim.
3. Asks the store of each tenant in turn, from the tenant after the last one that gave messages, until it has `maxCount` messages.
4. Skips a tenant whose known next due time is later than now, or that has no pending message. One claim in each `MaxPollInterval` asks all tenants.
5. Skips a tenant whose store gives an error, and logs the error with the tenant, event 1502 (D173). A cancel of the claim of a tenant, as `FailureTypes.OperationCancelled` or as `OperationCanceledException` at the stop, fails the claim only when the claim has no message yet. Else the claim gives the messages that it claimed before the cancel, with no error, so the loop releases them at the stop (D465).

The known next due times:

- A claim keeps the next due time of each tenant and channel.
- A successful `AddAsync` or `RetryAsync` of a tenant store of the same process clears the known times of its tenant. A recorded try or a failure with a next try time clears them too. So the next claim asks that tenant.
- A message that another process adds is found by the next claim that asks all tenants, at most `MaxPollInterval` later.

Other rules:

- The claim order of D144 holds only inside the storage of one key. A claim returns the messages of the system storage first, and then the messages of each tenant in turn.
- `RecordTryAsync`, `CompleteAsync`, and `FailAsync` go to the store of the tenant of the message.
- `ReleaseAsync` groups the messages by tenant, and calls the store of each tenant with only its messages, at the same time. So a store that answers slowly at the stop does not hold the release in the other stores (D465). An exception of one store becomes `FailureTypes.Exception` for its tenant (D368), and the other stores still release their messages. It adds the counts, clears the known next due times of each tenant with a released message, and returns the first error after each call ended (D457).
- The state methods of the channels, `GetChannelStatesAsync` too, go to the store of `TenantKey.None`.
- `CountAsync` sums the counts of all stores. `DeleteTestDataAsync` and `PurgeAsync` call each store, and `PurgeAsync` stops at `maxCount` messages in total. Each of them returns the first error.
- The composite asks each tenant store. With many tenants, this sweep costs more time than the sends, so use one shared storage there.

### 1.12 Tenant registry

A tenant registry store keeps the tenants of the whole system (D391, section 4.26 of the design):

- The tenants belong to the whole system, not to a tenant (D114). So the store has no tenant field and no `For(TenantKey key)`. With a storage for each tenant, the store uses the system storage.
- An entry is a `TenantEntry`. A save writes the entry only when the stored revision is `entry.Revision - 1`, and a missing entry has the revision 0. Else it gives `FailureTypes.Conflict` (D79). The library commands give each entry its revision and its `LastModifiedAtUtc`.
- A delete of an unknown tenant succeeds. After a delete, a new entry starts at the revision 1 again.
- `GetTenantsAsync` gives the entries in the ordinal order of the ids, so that each store gives the same turns of the dispatch composites. Two ids that differ only in case are two entries.
- `GetTenantAsync` reads one entry by its key in the storage, for example with a primary key or the `_id` of a document. `UseStoredTenants` calls it for each request of a management route, so it must not read the whole list.
- An id with an accented letter, or with characters that a file name escapes, round-trips.

### 1.13 Health check

The health role `IStoreHealthCheck` has `CheckHealthAsync`, with the shape of `ITransport.CheckHealthAsync` (D441, D551). Each dispatch store of the inbox and of the outbox implements it. The store checks of the health checks cast the registered dispatch store of their side to it, and call it (section 4.27 of the design):

- The check gives no error when the store can read its storage, and the error of `FailureType` when it cannot. It changes no message, and writes no row that a query or a claim reads.
- The check reads as little as it can. A store check calls it only when no claim of the loops of the store is newer than `TrafficWindow`, and keeps its result for `CacheDuration` (D434).
- The in-memory stores give no error.
- The file stores check that the root folder exists, and that the process can create, read, and delete a probe file with the extension `.probe` in the folder of the store. The store creates its folder, as it does at its first write. The file stores read only the message files, so a probe file that a crash leaves is no message.
- The SQLite stores run `SELECT 1 FROM MsgHatchInbox LIMIT 0` or `SELECT 1 FROM MsgHatchOutbox LIMIT 0`, so a missing table gives an error.
- The EF Core stores run a query of no row on their table, `Where(_ => false)`, on each provider. A missing table gives an error.
- The MongoDB stores send `ping` to the database, and read no document of their collection with a filter on the `_id` `MinKey`.
- With a storage for each tenant, `TenantInboxDispatchStore` and `TenantOutboxDispatchStore` check the store of each storage, and give the first error. The store check counts the storages and the failed storages, and the events 1505 and 1506 have the tenant ids (D438).

## 2. JSON file stores

`MsgHatch.Data.FileSystem` keeps one JSON file for each message (D26). `UseFileStores(rootPath)` selects the inbox and the outbox under one root folder.

The root folder of each file store must exist, and no store creates it (D619): the inbox, the outbox, the registry settings, the tenant registry, the attachment files, the subscriptions, and the templates. Each operation on a missing root folder, a read or a write, gives `FailureTypes.Unavailable` with no file access, so a retry succeeds after the mount of a volume. A store creates each folder below the root. `FileFailures.Run(root, operation)` makes the check for each store of the two file packages, and the template store makes its own.

### 2.1 Folders

```
{RootPath}/
├── inbox/
│   ├── pending/  claimed/  done/  failed/
│   └── ids/{tenantFolder}/{id}
├── outbox/
│   ├── {channel}/
│   │   ├── pending/  claimed/  done/  failed/
│   │   └── states/{version:D10}.json
│   └── ids/{tenantFolder}/{id}
├── test/
│   ├── inbox/      (the same layout, for test messages)
│   └── outbox/     (the same layout, for test messages)
├── subscriptions/  (the subscription store, section 2.6)
└── registry/       (the registry settings store, section 2.7)
    ├── channels/{channel}.json
    ├── message-types/{type}.json
    └── tenants/{tenant}.json   (the tenant registry store, section 2.7.1)
```

- The outbox has a folder for each channel, so a claim reads only the files of its channel (D104).
- The status folder of a file is its status: `pending`, `claimed`, `done`, `failed`, or `cancelled`. An add writes a file into the folder of its status, so a message that is added as `Cancelled` is never claimed. An unknown status throws `ArgumentOutOfRangeException`, and the store writes no file (D-17 of D385).
- A store writes each new content to a temporary file `{32 hex digits}.tmp` in the folder of its target, sends it to the disk with `Flush(flushToDisk: true)`, and then gives it its name with a rename (D-5 and D-6 of D385). So a crash leaves the old file or the new file whole, and at most a temporary file. This includes the state rows of the channels and the registry entries.
- `{tenantFolder}` is `no-tenant` for no tenant, and `tenants/{tenant name}` for a tenant.
- The id marker `ids/{tenantFolder}/{id}` records a stored key (D519). While an add runs, the marker holds 2 lines of UTF-8 text with `\n` after each line: the path of the temporary file and the path of the message file. Each path is relative to the folder of the add, `inbox` or the folder of the channel, with `/` between its parts on each operating system, for example `pending/0f8e7d6c5b4a39281706f5e4d3c2b1a0.tmp`. After the rename of the temporary file, the marker has the length 0. An empty marker is a stored message, as each marker of an earlier version. Section 2.5 has the protocol.
- A file `{id}.{32 hex digits}.stale` in the folder of the markers is the rest of a take-over that a stop of the process cut. It is not a marker of an id, and nothing reads it.
- The file `takeover.lock` in the folder of the markers is the lock of the take-overs of that folder (D535). It has no content, and it stays. It is not a marker, because the name of a marker is a GUID with no dot.
- From phase 64, the folder of a channel and the file of a registry entry have the name of the channel or the message type escaped as an id, for example `^email` for `Email`, because Windows and macOS ignore the case of a name (D385). So `Email` and `email` have two folders. A store reads the channel or the message type from the content of a file, and never from its name.
- A file or folder name has at most 255 characters, the limit of NTFS, ext4, and APFS. A store checks each path of an id before it writes, and a longer name gives `FailureTypes.ValidationFailed` and not `FailureTypes.Unavailable`, because a retry cannot store it (D385). The message of the error is the fixed sentence "A file or folder name of the file store must have at most 255 characters, the limit of NTFS, ext4, and APFS, and the operating system also has a limit for the whole path. Use a shorter id or a shorter root folder (D385).", and then the name of the exception type and its `HResult` (D496). The operating system also throws `PathTooLongException` for a whole path that is too long, so the sentence gives both fixes. Windows gives a plain `IOException` for such a name, so the check is in the store (checked fact). The longest name of the inbox is the message file `{dueAtUtc}_{sequence}_{id}_{tenant}.json`, with 71 characters and the escaped tenant, so a tenant whose escaped name has more than 184 characters gives this error. In the outbox, the folder of the marker is the escaped tenant, so the limit is 255 characters.

### 2.2 Message format

A file name is `{dueAtUtc:yyyyMMddHHmmssfff}_{sequence:D10}_{key}.json`:

- `dueAtUtc` is the next try time. In `claimed`, it is the end of the lease.
- `sequence` comes from one counter of the store instance, which `Interlocked.Increment` raises for each new file name (D-12 of D385). So a sort by name keeps the add order of the messages with the same due time, also when an add of another due time comes between them (D144). The counter starts at 1 in each instance, so the order holds for the adds of one instance in a row (D26).
- The key of an outgoing message is its id. The key of a received message is its id and the name of its tenant.
- A store finds the file of a key with the search pattern `*_{key}.json`, and takes only a file whose name has exactly the key after the time and the sequence. The pattern alone also finds the file of a tenant whose name is the id of a received message with no tenant, because the key of that file ends with `_{id}`.
- The name of a tenant or another id in a name is escaped with `Uri.EscapeDataString`. Then each capital letter A to Z becomes `^` and the small letter, because Windows and macOS ignore the case of a name, but an id is case-sensitive. Each `.` becomes `%2E`, so that no id names the folder `.` or `..`, and Windows cannot remove a final dot (D359). A name that Windows reads as a device, `con`, `prn`, `aux`, `nul`, `com0` to `com9`, or `lpt0` to `lpt9`, gets its first letter as the percent escape of the scheme: for example `%63on` for `con`, `%6^eul` for `nul`, and `%6^cpt1` for `lpt1` (D481, D493). Windows gives a device, not a file, for such a name, also with an extension, for example `nul.json`. An id such as `CON`, `con.x`, or `console` keeps its name. From phase 79 (version 0.25.0), the stored name of such an id changes. On Windows, no working store has a file or a folder with one of the 24 names. On Linux and macOS, a store with such a name needs a rename before the start of version 0.25.0, for example of the folder `outbox/con` to `outbox/%63on`, or of the file `registry/tenants/nul.json` to `registry/tenants/%6^eul.json`. This applies also to the files of a tenant of the SQLite stores, the folders of the subscription store, and the scope and tenant folders of the file template store.

The file holds the message as `MsgHatchJson` writes it. Section 4.5 of the design shows a whole outgoing message file with one failed try. The object `delivery` has the required `claimCount` (D515, D602). A claim moves a file with no such property to `failed`, as a file with no `tryCount`.

### 2.3 Publish tries

- The file of an outgoing message has the property `tries`: an array of the publish tries, in the order of their record. `MsgHatchJson` ignores this property when it reads a message.
- `RecordTryAsync` writes the new content through a temporary file and a rename, into the folder of the new status, with the next try time as the due time. Then it deletes the old file. So a reader never sees half a file.
- `RecordTryAsync` runs while no claim, retry, cancel, or other try record of the same store instance runs. Without this gate, 8 parallel records of the first try of each of 20 messages kept one try for each message, but about 55 of the 160 calls gave `FailureTypes.Unavailable`, because a rename or a delete found the file of another caller (checked after phase 18).
- A file of a received message has no `tries`.

### 2.4 Claim pattern

- A claim renames each due file from `pending` into `claimed`, with the lease end as its new time prefix (D103). A file in `claimed` is due again when its lease ends.
- A rename is atomic. The first caller that moves a file wins, and the others skip that file. The claims of one store instance take turns.
- On Windows, a rename goes through a handle of the source. So two processes on one folder can rarely claim one file in the same lease.
- A claimed file that the code cannot read stays out of the claim. A file with a newer version stays in `claimed` for a newer instance. A file with a permanent error moves to `failed`.
- The lease write of a claim writes the lease end and `ClaimCount` plus 1 into the JSON of the file (D515). It goes through a temporary file and a rename. On Windows, a rename onto a file that a query of another process holds open fails. Such a file stays out of the claim, stays in `claimed`, and is due again at the end of the lease. The claim takes the other files (D-10 of D385).
- A release (D457) works while no claim runs. For each message, it finds the file in the root of its flags, reads it, and writes the released state of `DeliveryState.ReleasedAt`, with `ClaimCount` minus 1, with `MessageFiles.Replace`. So the file moves from `claimed` to `pending`, with `nowUtc` as its time prefix. A file that the code cannot read, or that another process holds open, is not released, and the release goes on with the next file.
- Each state row of a channel is the file `{channel}/states/{version:D10}.json` (D277). `MessageFiles.TryCreate` writes the whole row to a temporary file, and gives it the path of its version with a call that fails when the file exists: `link()` on Linux and macOS, and `File.Move` with no overwrite on Windows (D312). So of two parallel inserts of one version, only the first succeeds, and a reader never sees half a file. The file with the highest version is the current state.
- A reader opens a state file with `FileShare.Read | FileShare.Delete`. Windows renames a file through a handle with delete access, so a reader that does not share delete gets a sharing violation on the file that a parallel insert just named.
- On Unix, `File.Move` with no overwrite is not enough. .NET does it as `lstat` of the target and then `rename`, and `rename` replaces a file that another caller created between the two calls. An error of `link()` other than `EEXIST`, for example on a file system with no hard links, gives `FailureTypes.Unavailable`.
- `TryStartChannelCheckAsync` holds the lock file `{channel}/states/check.lock` open with no sharing. Then it reads the latest file, and writes the row with the new next check time through a temporary file and a rename (D-5 of D385). So of two parallel callers, only one starts the health check of the channel, and a crash leaves the old row whole. A caller that cannot take the lock, or cannot read the latest file, gets `false`. On Windows, a rename while a reader holds the latest file gives `FailureTypes.Unavailable`, and the next try starts the check.
- A store of version 0.16.0 holds the state file itself, and not the lock file. So when instances of 0.16.0 and 0.16.1 run on one folder, two instances can start the check of one channel.
- Each state row file has `schemaVersion` as its first property (D376). A file with no version is version 1, and a newer version gives `FailureTypes.UnsupportedVersion`.
- A golden-file sample `ChannelState.v1.json` of the file store tests keeps the row format, with camelCase names, enum values as strings, and `previousDuration` as a `TimeSpan` text.

### 2.5 Two parts and the tenant field

- `FileSystemInboxStore` and `FileSystemOutboxStore` are the dispatch stores. `For(key)` gives the tenant store of a key.
- The tenant is the property `tenant` of the message document, and a part of the key of a received message.
- An add of a message has 3 steps (D519):
  1. It writes the message to a temporary file in the folder of its status.
  2. It creates the id marker with its 2 lines (section 2.1) with `MessageFiles.TryCreate`. So the marker gets its content and its name in one step, and of 2 parallel creators only the first succeeds.
  3. It renames the temporary file to the message file, and sets the length of the marker to 0.
- When the rename of step 3 finds no temporary file, another caller finished the add, so the add keeps the marker. Each other exception of the rename deletes the marker and the temporary file, so the next add can store the message.
- An add that finds a marker deletes its own temporary file. For an empty marker, the key is stored, so `AddAsync` ignores the message. For a marker with content, the add finishes the add of the marker in this order:
  1. When the message file of the marker exists, or the search of section 2.2 finds a file of the key, it sets the length of the marker to 0, and ignores the message.
  2. Else it renames the temporary file of the marker to the message file of the marker with no overwrite, sets the length of the marker to 0, and ignores the message. When the rename finds no temporary file, it does step 1 one more time.
  3. Else it takes the marker over (D535). It holds the lock file `takeover.lock` of the folder of the markers with `MessageFiles.TryLock`, and reads the marker one more time. It renames the marker to `{id}.{32 hex digits}.stale` only when the marker still has the text of the first read. Then it deletes that file, and starts again as a new add. A busy lock, a changed text, or a rename that finds no marker also starts the add again.
- An add starts at most 3 times. Then `AddAsync` gives `FailureTypes.Unavailable`. The exception of the error holds the text "The file store cannot take over the id marker of an unfinished add after 3 tries. Add the message again.", because the text of the error itself is the fixed sentence of a file failure (D490). A read of the marker that finds no marker also starts the add again (D531).
- A marker whose text is not 2 paths inside the folder of the add, for example a path with `..` or a rooted path, has no temporary file and no message file of its own. So the add uses only the search and the take-over, and no path of a marker leaves the folder of the add.
- On Linux, one caller wins a rename with no overwrite, and each other caller gets `FileNotFoundException`. On Windows, a rename goes through a handle of the source, so 2 callers can both rename one source. In a probe with 2 or 8 callers, each caller succeeded in about 99 % of 2,000 rounds (checked fact, D531). So 2 callers that finish one add both rename its temporary file to the one message file of the marker, and one file stays. The take-overs of one folder of markers run one at a time, because each take-over holds the lock file.
- The text of a marker holds the unique name of its temporary file, so 2 markers never have the same text. With no lock and no compare, caller B read a marker, caller C took it over and created its own marker, and then B renamed the marker of C. C got `FailureTypes.Unavailable` for a stored message, and B stored a second message file of the id. In a test with a marker of a stopped add with no file and 8 callers, 45 of 100 rounds failed, and 17 of them stored 2 files of one id (checked fact, D535).
- `MessageFiles.TryCreate` reads a failed create as an existing marker only by the error code: `EEXIST` of `link()` on Linux, and `ERROR_ALREADY_EXISTS` (`HResult` `0x800700B7`) of `File.Move` on Windows (checked fact, D535). A check of the file after the failure can miss the marker, because a take-over can remove it in that time.
- The add reads a marker and sets its length to 0 with `FileShare.ReadWrite | FileShare.Delete`, so a reader does not stop a truncate or the rename of a take-over. A reader saw a marker with its 2 lines or empty, and never with a part of its content (checked fact on Windows and Linux).
- A stop of the process in an add leaves at most a temporary file, a marker with the paths of the add, or a file `*.stale`. The sender of an event and the inbox add again after a stop, so the next add of the same id finishes the add, and the store needs no scan at its start. A take-over trusts one search, which can miss a file that a claim of another process renames at that time.
- A test message goes under `{RootPath}/test/inbox` or `{RootPath}/test/outbox`. `DeleteTestDataAsync` deletes the `test` folder of its store.
- A query, a purge, and a count read each file of the matching status folders, and skip a file that the code cannot read (D167). They also skip a file that a claim renames during the read, or that another process holds open with no sharing (D-9 of D385). A purge deletes the file and the marker of its key.
- A retry, a cancel, and a purge run while no claim and no other change of the same store instance runs (D-11 of D385). They write the file through a temporary file into the folder of its new status, for example `failed` to `pending` for a retry, or `pending` to `cancelled` for a cancel.

### 2.6 Subscription store

`MsgHatch.Subscriptions.Data.FileSystem` keeps one file for each subscription (D78, D149):

- The path is `{RootPath}/subscriptions/{tenantFolder}/{MessageType}/{level}/{ownerId}/{id}.json`. The level folder is `default`, `company`, or `user`, and `default` is also the owner folder of the default level.
- The file holds `schemaVersion` 1, `tenant`, the fields of `Subscription`, and the channel settings as the object `settings` with `settingsType` and `settingsVersion`.
- From phase 64, the folder of the message type is the escaped name of the message type (D385).
- `FindForDeliveryAsync` reads only the folders of the requested owners, and keeps only the subscriptions of the message type (D385).
- A company or a user whose escaped id has more than 255 characters gives `FailureTypes.ValidationFailed` before the store locks a folder (D385).
- `QueryAsync` and `CountAsync` read each file of the tenant, and make the page or the counts in memory, in the ordinal order of the id text (D377). `SubscriptionQuery.Matches` applies the filters, with the kind, the channel, and the mandatory flag (D560). So a list reads each subscription of the tenant, and the file store suits a small number of subscriptions.
- A file lock on the owner folder serializes the changes of one owner. A change while another caller holds the lock gives `FailureTypes.Unavailable`.

### 2.7 Registry settings store

`FileSystemRegistrySettingsStore` keeps one file for each entry under `{RootPath}/registry` (section 4.20 of the design). `UseFileStores` registers it.

- The name of a file is the escaped name of the channel or the message type, and `.json` (D385). A name of 126 characters or more with only capital letters gives a file name of more than 255 characters, and `FailureTypes.ValidationFailed`.

- The file holds the entry as one JSON document with camelCase names, for example `{"schemaVersion":1,"channel":"Email","displayName":"Shop email","description":null,"enabled":false,"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}`. A message type file also has `disabledChannels` as an array of channel names.
- A new entry, with the revision 1, is a file that the store creates with `MessageFiles.TryCreate`, as a state row of a channel (section 2.4). So of two writers only one creates it, and the other gets `FailureTypes.Conflict`.
- A change and a delete hold the lock file `registry/write.lock` open with no sharing. A change reads the stored revision, and writes the entry through a temporary file and a rename (D-5 of D385). So a crash leaves the old entry or the new entry whole. A change or a delete while another caller holds the lock gives `FailureTypes.Unavailable`. On Windows, a change while a reader holds the file of the entry also gives `FailureTypes.Unavailable`.
- A store of version 0.16.0 holds the file of the entry, and not the lock file. So when instances of 0.16.0 and 0.16.1 run on one folder, a change of the older instance can be lost with no `FailureTypes.Conflict`. Stop each instance of 0.16.0 before the first instance of 0.16.1 starts.
- A file with invalid JSON, the JSON null, or an invalid channel or message type name gives `FailureTypes.SerializationFailed` for the whole read.
- A file with no `schemaVersion` is version 1. A newer version gives `FailureTypes.UnsupportedVersion` for a read and for a change, so an older instance never writes its format over a newer file (D376).

### 2.7.1 Tenant registry store

`FileSystemTenantRegistryStore` keeps one file for each tenant under `{RootPath}/registry/tenants` (section 1.12, D391). `UseFileStores` registers it.

- The name of a file is the escaped tenant id and `.json`, with `FileNames.Escape` (D359): for example `^north%2Ecom.json` for `North.com`. So two ids that differ only in case are two files. An escaped name of more than 255 characters gives `FailureTypes.ValidationFailed`.
- The file holds the entry as one JSON document with camelCase names, for example `{"schemaVersion":1,"tenant":"North.com","displayName":"North shops","description":null,"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}`.
- A new entry is a file that the store creates with `MessageFiles.TryCreate`, so of two writers only one creates it. A change and a delete hold the lock file `registry/tenants/write.lock`, and a change writes through a temporary file and a rename (D-5 of D385). A change or a delete while another caller holds the lock gives `FailureTypes.Unavailable`.
- `GetTenantAsync` reads only the file of the escaped id. `GetTenantsAsync` reads each file of the folder, and orders the entries by the ordinal order of the ids.
- A file with invalid JSON, the JSON null, or an invalid tenant id gives `FailureTypes.SerializationFailed`. A newer `schemaVersion` gives `FailureTypes.UnsupportedVersion` (D376).

### 2.8 Versioning and limits

- Each message document has `schemaVersion` and `contentVersion`, each subscription file has `schemaVersion` and `settingsVersion`, and each state row file and registry file has `schemaVersion` (D376).
- The folder must allow an atomic rename, and on Linux and macOS also hard links. A network share often does not (section 6 of the design).
- The file stores suit a small volume and one machine. The file subscription store has the comment `ponytail: one file for each subscription and a folder lock suit small subscription sets, use a database store for many owners`.

## 3. SQLite stores

`MsgHatch.Data.Sqlite` keeps the inbox and the outbox in one SQLite file (D55). `UseSqliteStores(connectionString)` selects them, and `UseSqliteSubscriptionStore()` can share the same file.

### 3.1 Tables

The table and column names are the C# property names (D56):

| Table | Columns |
|---|---|
| `MsgHatchSchema` | `Version`: the schema version 1 (section 3.8) |
| `MsgHatchInbox` | `Sequence INTEGER PRIMARY KEY`, `TenantId`, `Id`, with `UNIQUE (TenantId, Id)`, the columns of `DeliveryState`, `SchemaVersion`, `ContentType`, `ContentVersion`, `Flags`, `TraceParent`, `Content` (the event as JSON), and `ClaimCount` |
| `MsgHatchOutbox` | `Sequence INTEGER PRIMARY KEY`, `Id TEXT UNIQUE`, `TenantId`, the columns of `DeliveryState`, `SchemaVersion`, `SourceMessageId`, `MessageType`, `Channel`, `TargetKind`, `TargetId`, `ContentType`, `ContentVersion`, `Flags`, `TraceParent`, `TraceType`, `Trace`, `Content` (the envelope as JSON), `Tries` (a JSON array), and `ClaimCount` |
| `MsgHatchChannelState` | `Channel`, `Version`, `Kind`, `SinceUtc`, `PreviousKind`, `PreviousDurationMs` (an integer), `Reason`, `NextCheckAtUtc`, `ErrorCode`, `ErrorName`, and `Note`, with `PRIMARY KEY (Channel, Version)`: one row for each state of a channel (D277) |
| `MsgHatchChannelEntry` | `Channel TEXT PRIMARY KEY`, `DisplayName`, `Description`, `Enabled` (0 or 1), `Revision`, and `LastModifiedAtUtc`: one row for each channel entry (section 4.20) |
| `MsgHatchMessageTypeEntry` | `Type TEXT PRIMARY KEY`, `DisplayName`, `Description`, `Enabled` (0 or 1), `DisabledChannels` (a JSON array of channel names), `Revision`, and `LastModifiedAtUtc`: one row for each message type entry (section 4.20) |
| `MsgHatchTenantEntry` | `Tenant TEXT PRIMARY KEY`, `DisplayName`, `Description`, `Revision`, and `LastModifiedAtUtc`: one row for each tenant of the tenant registry (section 1.12) |

- The partial index `(NextTryAtUtc) WHERE Status = 'Pending'` of the inbox and `(Channel, NextTryAtUtc) WHERE Status = 'Pending'` of the outbox hold only the backlog and the claimed messages (D104).
- No index holds `Flags` (D375). A bit test cannot seek in an index, so `DeleteTestDataAsync` scans the table (checked fact of phase 64).
- From phase 64, the partial index `IX_MsgHatchOutbox_Purge` on `(COALESCE(LastTryAtUtc, CreatedAtUtc)) WHERE Status IN ('Done', 'Failed', 'Cancelled')` gives the finished messages of the outbox in the order of the purge, so the purge reads only the oldest finished messages and needs no sort (D385). With no index, SQLite scans the table and sorts in a temporary B-tree (checked fact). The inbox has no such index.
- The index `(TenantId, CreatedAtUtc, Id)` of each message table serves the pages of a query. The indexes `(TenantId, TargetKind, TargetId, CreatedAtUtc)` and `(SourceMessageId)` of the outbox serve the filters of a target and of an event. They come with `CREATE INDEX IF NOT EXISTS`, so they changed no schema version.
- A query is one `SELECT` with `ORDER BY CreatedAtUtc DESC, Id DESC LIMIT @limit`, and the cursor in the `WHERE` clause. A retry and a cancel are each one `UPDATE` of the rows of the ids, and the cancel of the outbox adds its try with `json_insert`. The retry sets `ClaimCount = IIF(Status = 'Failed', TryCount, ClaimCount)` (D515).
- A purge is one `DELETE` of the finished rows, in the order of their finish time, with `LIMIT @maxCount`. A count is one `SELECT` with `GROUP BY MessageType, Channel, Status, (Flags & 1) <> 0`.
- `Sequence` keeps the add order. The SQLite documentation says that `VACUUM` can change the `rowid` of a table with no `INTEGER PRIMARY KEY` (D144).
- Enum values are text, and `Flags` is an integer (D375). Times are ISO 8601 text in UTC, for example `2026-10-31T08:00:00.0000000Z` (D57).
- The tables have no `NOT NULL` constraint, because `INSERT OR IGNORE` also skips a row that breaks a `NOT NULL` constraint, with no error. This includes `ClaimCount INTEGER`, the last column of each message table, which the store writes at each add (D515, D602).
- The registry tables of phase 16 come with `CREATE TABLE IF NOT EXISTS`, so a database of an earlier phase gets them at its first open, and they changed no schema version.

### 3.2 Message format

- `AddAsync` writes the whole message with `MsgHatchJson` (D143). SQLite takes the event or the envelope, the route trace, and the trace discriminator out of that document into their columns, with `json_extract`.
- To read a message, one SQL expression puts the columns back into one document with `json_object`, and `MsgHatchJson` reads it as the closed type.
- A column with invalid JSON goes into the document as a JSON string. So one edited row gives the error of that row, and does not fail the whole claim.

### 3.3 Publish tries

`RecordTryAsync` is one statement:

```sql
UPDATE MsgHatchOutbox
SET Tries = json_insert(Tries, '$[#]', json_object('tryNumber', @tryNumber, ...)), TryCount = @tryNumber, ...
WHERE Id = @id AND TryCount = @tryNumber - 1
```

- A changed row count of 0 means that the try is already recorded, or that the message is not stored (D27).
- Only then a second statement reads whether the id is stored. An id that is not stored gives `FailureTypes.NotFound`.

### 3.4 Claim pattern

1. With no write lock, the claim reads `MIN(NextTryAtUtc)` of the pending rows, of its channel for the outbox. The outbox claim also reads the latest row of its channel in `MsgHatchChannelState`. With a down row, it claims nothing, and returns the row as `ClaimResult.Down` (D106). With no due row, it returns the minimum as `NextDueAtUtc`.
2. Else it starts a `BEGIN IMMEDIATE` transaction, which holds the write lock from its start.
3. A first statement reads the first due rows in the claim order: `ORDER BY NextTryAtUtc, Sequence LIMIT @max` (D144).
4. A second statement leases these rows with `UPDATE ... SET NextTryAtUtc = @leaseUntilUtc, LeaseUntilUtc = @leaseUntilUtc, ClaimCount = ClaimCount + 1 WHERE Sequence IN (SELECT value FROM json_each(@sequences)) RETURNING ...`. `RETURNING` gives each row with its values after the update, so each claimed message has the new count (D515, checked fact of phase 80). SQLite gives the rows of `RETURNING` in an arbitrary order, so the store returns them in the order of the first statement.
5. When the first statement reads fewer than `maxCount` rows, a third statement reads `MIN(NextTryAtUtc)` of the pending rows as `NextDueAtUtc`. Else `NextDueAtUtc` is now, because more rows can be due.

A claimed row that the code cannot read stays out of the result. A transient error, for example a newer version, keeps the row pending until the lease ends. A permanent error sets the status `Failed`, ends the lease, and writes `{ErrorName}: {message}` into `LastError`.

A release (D457, D462) opens one connection, and runs one `UPDATE` for each group of messages with the same lease end, and for the inbox also the same tenant: `SET NextTryAtUtc = @nowUtc, LeaseUntilUtc = NULL, ClaimCount = ClaimCount - 1 WHERE LeaseUntilUtc = @leaseUntilUtc AND Id IN (SELECT value FROM json_each(@ids))`, with `TenantId = @tenantId` for the inbox. A message with no lease end gives no update. The count is the sum of the changed rows.

A state row is one `INSERT OR IGNORE`, and a changed row count of 0 means that another caller added the version first. `TryStartChannelCheckAsync` is one `UPDATE` of the latest version with the condition `NextCheckAtUtc <= @now`. A changed row count of 1 means that this caller runs the health check. The table `MsgHatchChannelDown` of a database of an earlier phase stays unused, with no data migration.

### 3.5 Two parts and the tenant field

- `SqliteInboxStore` and `SqliteOutboxStore` are the dispatch stores. `For(key)` gives the tenant store of a key.
- The tenant is the column `TenantId`. The store writes an empty text for no tenant, so a unique index treats "no tenant" as one value.
- `UNIQUE (TenantId, Id)` of the inbox lets two tenants give the same message id. The claim uses `Sequence`, not the id.
- `AddAsync` uses `INSERT OR IGNORE` in one transaction for the batch, so a second add of an id changes nothing.

### 3.6 Subscription store

`MsgHatch.Subscriptions.Data.Sqlite` keeps the table `MsgHatchSubscription`, and its own schema version in `MsgHatchSubscriptionSchema`, so it can share the file of the core stores:

- The columns are the fields of `Subscription`, with `TenantId`, `SettingsType`, `SettingsVersion`, `Settings` (the channel settings as JSON, D149), and `NamedUsers` (a JSON array, or null).
- The unique index on `(TenantId, MessageType, Level, CompanyId, UserId, Channel, Recipients)` stops a duplicate, and also serves `FindForDeliveryAsync`. So the table has no second index (checked fact of phase 10).
- `FindForDeliveryAsync` is a `UNION ALL` of one `SELECT` for each level, and the user branch has `CompanyId = ''`, because a row of the user level stores an empty company. So SQLite seeks the index on `(TenantId, MessageType, Level)` for the default level, with `CompanyId` for each company id, and with `CompanyId` and `UserId` for each user id (D522, D534). SQLite plans each operand of an `OR` alone. The old statement had one `OR` of the 3 levels, so its plan was one `SEARCH` on `(TenantId, MessageType)` that read each subscription of the tenant and the message type, and the term `CompanyId = ''` alone did not change that plan (checked facts of phase 80).
- The store writes an empty text for a missing tenant, company, user, or channel, because SQLite treats each NULL as a different value in a unique index.
- `UpdateAsync` uses `WHERE Id = @id AND Revision = @expected`. A changed row count of 0 gives `FailureTypes.Conflict`.
- `QueryAsync` reads one page with `Id > @after`, `ORDER BY Id`, and `LIMIT @limit`. The filters are equality tests on the columns `MessageType`, `CompanyId`, `UserId`, `Level`, `Kind`, `Channel`, and `Mandatory`, with no new index, in the page and in the count (D560). `CountAsync` uses `GROUP BY MessageType, Level` (D377). `Id` is the primary key, and SQLite compares text with the binary collation, so the order is the ordinal order of the id text.

### 3.7 Registry settings store

`SqliteRegistrySettingsStore` keeps the registry settings in the tables `MsgHatchChannelEntry` and `MsgHatchMessageTypeEntry` of the same database (section 4.20 of the design). `UseSqliteStores` registers it.

- A new entry, with the revision 1, is an `INSERT OR IGNORE`. A change is an `UPDATE ... WHERE Channel = @name AND Revision = @revision - 1`, or with `Type` for a message type. A changed row count of 0 gives `FailureTypes.Conflict`.
- `GetEntriesAsync` reads each table with `ORDER BY` the name. The names have only ASCII letters, digits, and `_`, so the binary order of SQLite is the ordinal order.
- A row with invalid JSON in `DisabledChannels`, an invalid name, or an invalid time gives `FailureTypes.SerializationFailed`.

### 3.7.1 Tenant registry store

`SqliteTenantRegistryStore` keeps the tenants in the table `MsgHatchTenantEntry` of the same database (section 1.12, D391). `UseSqliteStores` registers it, and `UseSqliteTenantStores` registers it on the system file.

- The primary key is `Tenant` with the binary collation of SQLite, so two ids that differ only in case are two rows. `GetTenantAsync` reads one row by the key.
- A new entry, with the revision 1, is an `INSERT OR IGNORE`. A change is an `UPDATE ... WHERE Tenant = @tenant AND Revision = @revision - 1`. A changed row count of 0 gives `FailureTypes.Conflict`.
- `GetTenantsAsync` reads all rows and orders them by the ordinal order of the ids in .NET, because the binary order of UTF-8 in SQLite differs from the ordinal order of UTF-16 for a character outside the Basic Multilingual Plane.
- The schema creates the table with `CREATE TABLE IF NOT EXISTS`, and the table changes no version in `MsgHatchSchema`, because an older instance reads no tenant table. Checked fact of phase 66: an instance of version 0.16.1 opens a database file with the table, passes the version check, and writes a registry entry.

### 3.8 Connections, versioning, and limits

- Each operation opens its own connection. `Microsoft.Data.Sqlite` pools the connections.
- The first operation in the process sets `PRAGMA journal_mode = WAL`, reads the schema version, and creates the tables with `CREATE TABLE IF NOT EXISTS`, one time for each connection string.
- A busy database waits through the command timeout, the `Default Timeout` of the connection string, 30 seconds by default (checked fact of phase 8). Each open of a connection sets `PRAGMA busy_timeout` to the command timeout, so SQLite waits for the lock with sleeps of 1 to 100 ms, and a writer gets the lock soon after it is free (D342). Without the pragma, `Microsoft.Data.Sqlite` sleeps 150 ms before each new try, and a writer can lose the lock many times in a row. After the command timeout, the store gives `FailureTypes.Unavailable`.
- A SQLite error gives an error type by its primary result code (D-14 of D385). `SQLITE_READONLY`, `SQLITE_PERM`, and `SQLITE_AUTH` give `FailureTypes.Rejected`. `SQLITE_CORRUPT` and `SQLITE_NOTADB` give `FailureTypes.SerializationFailed`. Each other code, for example `SQLITE_BUSY`, gives `FailureTypes.Unavailable`. So a sender does not try again an error that a retry cannot fix.
- A null query or a null list of ids throws `ArgumentNullException` before the store opens a connection (D-14 of D385).
- The version of the store schema is in `MsgHatchSchema`. The first connection of the process to a database reads its highest version before it creates the tables. A version that is newer than the code gives `FailureTypes.UnsupportedVersion` for each operation, and the next operation reads the version again (D376). The subscription store reads `MsgHatchSubscriptionSchema` in the same way.
- `SqliteSchema` gets the version of its schema from its owner. The schema of the core stores and the subscription schema have the version 1, and no upgrade script, because each stored format starts at the version 1 with the release 1.0.0 (D602). A database of 0.27.0 to 0.28.4 has the version 2, so it gives `FailureTypes.UnsupportedVersion`. The first change of a SQLite schema after 1.0.0 brings back the upgrade loop of D515 and its 3 tests from the commit `bfd5a624`.
- The first connection reads the stored version in one transaction that starts with `BEGIN IMMEDIATE`, so no instance decides on a version that another instance changes. A new version table gets the version of the code. The version of each message is in the columns `SchemaVersion` and `ContentVersion`, and the version of a route trace is in `TraceType`.
- The database file must be on a local disk. The stores do not create the folder of the file. SQLite works only for processes on one machine.

### 3.9 A file for each tenant

`UseSqliteTenantStores` keeps one database file for each tenant (section 1.10, D125), with the selected tenant source (D393). `SqliteTenantStoreOptions` binds from the section `SqliteTenants` under the root of `AddMsgHatch`, by default `MsgHatch:SqliteTenants`:

| Option | Example | Rule |
|---|---|---|
| `TenantConnectionString` | `Data Source=data/msghatch-{tenant}.db` | Required. It must contain `{tenant}`. |
| `SystemConnectionString` | `Data Source=data/msghatch.db` | Required. It must not contain `{tenant}`. |

- The store puts the tenant id into `{tenant}` with the escape of the file stores (D172): `Uri.EscapeDataString`, then each capital letter A to Z as `^` and the small letter, and each `.` as `%2E` (D359). So the tenant `a|b` gives `msghatch-a%7^cb.db`, the tenants `Acme` and `acme` give `msghatch-^acme.db` and `msghatch-acme.db`, and the tenant `acme.com` gives `msghatch-acme%2Ecom.db`. From phase 79, a tenant with the name of a Windows device gets its first letter escaped, for example `msghatch-%6^eul.db` for `nul` (D493, section 2.2), so a file of such a tenant of an earlier version needs a rename.
- `SqliteInboxStore` and `SqliteOutboxStore` are keyed singletons with `KeyedService.AnyKey`, one instance for each key, on the file of that key. The tenant store of a key is `For(key)` of that instance.
- The system file holds the messages with no tenant, the state rows of the channels, and the registry settings of `SqliteRegistrySettingsStore`.
- Each file has the full schema of section 3.1, and the store creates it at the first operation on the file. So the first claim makes the file of each tenant of the tenant source.
- `UseSqliteTenantSubscriptionStore` of `MsgHatch.Subscriptions.Data.Sqlite` keeps the subscriptions of each key in the file of that key, with the same options.
- A setup with `UseSqliteStores` and `UseSqliteTenantStores` fails the startup validation, because two methods select the stores (D62). A value in code in both `UseSqliteTenantStores` and `UseSqliteTenantSubscriptionStore` fails it too (D150).

## 4. EF Core stores

`MsgHatch.Data.EFCore` keeps the inbox, the outbox, the state rows of the channels, and the registry settings in a database through EF Core, on each relational EF Core provider (D120, D318). The package has no SQL text and no provider name. `UseEntityFrameworkStores(o => o.UseSqlite(connectionString))` selects the stores on a provider with no MsgHatch package. The SQL Server package `MsgHatch.Data.EFCore.SqlServer` selects them with `UseEntityFrameworkSqlServerStores(connectionString)`, the PostgreSQL package `MsgHatch.Data.EFCore.PostgreSql` with `UseEntityFrameworkPostgreSqlStores(connectionString)`, and the MySQL package `MsgHatch.Data.EFCore.MySql` with `UseEntityFrameworkMySqlStores(connectionString)`. `MsgHatch.Subscriptions.Data.EFCore` adds the subscription store with `UseEntityFrameworkSubscriptionStore(o => o.UseSqlite(connectionString))`, `MsgHatch.Subscriptions.Data.EFCore.SqlServer` with `UseEntityFrameworkSqlServerSubscriptionStore(connectionString)`, `MsgHatch.Subscriptions.Data.EFCore.PostgreSql` with `UseEntityFrameworkPostgreSqlSubscriptionStore(connectionString)`, and `MsgHatch.Subscriptions.Data.EFCore.MySql` with `UseEntityFrameworkMySqlSubscriptionStore(connectionString)`.

The base package has feature folders, and the path of each folder is its namespace (D50):

| Folder | Types |
|---|---|
| The root | The types that a host uses: the three stores, `EntityFrameworkStoreOptions` with its validator, and `MsgHatchDbContext` |
| `DependencyInjection` | The setup methods and the migration step |
| `Messages` | The rows of the inbox, the outbox, and the channel states, with the queries, the claims, the documents, and the publish tries |
| `Registry` | The rows of the registry settings |
| `Model` | The column rules, the options of a context, and the error boundary of the operations |
| `Providers` | The API of a provider package: `IEntityFrameworkStoreDialect`, `EntityFrameworkStoreDialectExtensions`, and `ClaimStatementNames` |
| `Migrations` | The base classes of the migrations of a provider package, and the migrations assembly of the contexts |

### 4.1 Model and tables

`MsgHatchDbContext` maps the tables of section 3.1 with the same column names, in the schema of `EntityFrameworkStoreOptions.Schema`. The options bind from the section `EntityFramework` under the root of `AddMsgHatch`, by default `MsgHatch:EntityFramework`, and the default schema is `msghatch`. The schema keeps the tables apart from the tables of the host, so the table names have no prefix `MsgHatch`: `Inbox`, `Outbox`, `ChannelState`, `ChannelEntry`, `MessageTypeEntry`, and from phase 66 `TenantEntry` (D321, D391). A name such as `msghatch.MsgHatchOutbox` repeats the schema. The names keep PascalCase on each provider. The SQLite and MongoDB stores keep the prefix, because their databases have no schemas. In MySQL a schema is a database, so the MySQL dialect gives `HasSchemas` false, and the tables keep the prefix in the database of the connection: `MsgHatchInbox`, `MsgHatchOutbox`, `MsgHatchChannelState`, `MsgHatchChannelEntry`, `MsgHatchMessageTypeEntry`, and `MsgHatchTenantEntry` (D326). The option `Schema` then has no effect, so the startup validation fails when it is not the default `msghatch`. There is no table `MsgHatchSchema`: the history table of the migrations of each context keeps the version of its schema (section 4.9). SQLite has no schemas, so EF Core ignores the schema there.

| Value | Column | Rule |
|---|---|---|
| `Sequence` | `bigint` identity, the primary key of a message table (`INTEGER PRIMARY KEY AUTOINCREMENT` on SQLite) | It keeps the add order (D144). |
| A tenant, company, user, or target id | `nvarchar(256)` (`character varying(256)` on PostgreSQL, `varchar(256)` in `utf8mb4` on MySQL) | An empty text means no tenant. An id must be case-sensitive, so two tenants that differ only in case stay apart (D178). |
| A message id | `char(36)` in the format `D` (`character(36)` on PostgreSQL, `varchar(36)` on MySQL, because MySqlConnector reads a `char(36)` column as a `Guid`. A host on MySQL with no MySQL package sets `GuidFormat=None` in its connection string) | The text sorts as `Guid.CompareTo`, so the pages of a query keep the order of D112. EF Core gives each parameter the type of its column, so a parameter of a message id is a fixed ANSI text on SQL Server too. With an `nvarchar` parameter, SQL Server converts the column, and parallel adds of one id got the deadlock 1205 (checked fact after phase 18). |
| A message type, channel, content type, or trace type name, and a trace parent | `varchar(256)` | A longer value gives `FailureTypes.ValidationFailed` with the dialect of SQL Server, PostgreSQL, or MySQL, and `FailureTypes.Unavailable` with no dialect (D178, D322). The library writes a trace parent only in the W3C form, which has 55 characters in its version `00` (D601). |
| An enum value | `varchar(32)` | The name of the value, for example `Pending`. |
| A time | A UTC `DateTime` in the time type of the provider: `datetime2(7)` on SQL Server, text on SQLite, `timestamptz` on PostgreSQL, `datetime(6)` on MySQL | SQL Server and SQLite keep 100 ns. PostgreSQL keeps microseconds, and Npgsql cuts a time down to the microsecond with an integer division, so a time never comes back later than it was. MySQL keeps microseconds too, and the provider cuts a time down to the microsecond before the server can round it up (checked fact of phase 52). The store gives each time the kind UTC on a write and on a read, because a provider can refuse a time with no kind (D319). |
| The claim token and the due time before the claim | `ClaimToken` as `char(36)` (`varchar(36)` on MySQL), and `ClaimedDueAtUtc` | The values of the last claim of a message (section 4.4). |
| The claim count | `ClaimCount` as `int`, required, with no default | The number of the claims of a message that no release gave back (D515). Each add writes the count, so the column has no default (D601). |
| JSON | The option `JsonColumnType`, or else the JSON type of the dialect, or else the text type of the provider: `json` on PostgreSQL, `nvarchar(max)` on SQL Server, `TEXT` on SQLite, `longtext` on MySQL | `Content`, `Trace`, `Tries`, `DisabledChannels`, `Settings`, and `NamedUsers`. The property stays a `string`, and the store keeps its JSON work in C# (D176, D323). |

The collation of each text column comes from the option `TextCollation`, or else from the dialect of a provider package, or else from the database. The SQL Server package gives `Latin1_General_100_BIN2`, the PostgreSQL package gives `C`, and the MySQL package gives `utf8mb4_bin`, so an id or a name is case-sensitive and sorts in ordinal order. The MySQL package sets the character set `utf8mb4` on each table and not on the database, so a migration changes no setting of the database of the host. The default collation of SQLite, `BINARY`, is case-sensitive. A deterministic collation of PostgreSQL is case-sensitive too, but it can sort in another order than the ordinal order. A database with a case-insensitive default, for example SQL Server with `SQL_Latin1_General_CP1_CI_AS`, needs the option or a dialect. A JSON column has no collation, because no query compares or sorts a document, and PostgreSQL refuses a collation on `json` with the error 42804 (checked fact of phase 50).

The JSON type of the column is a choice between the check of each write and the speed (D323):

- PostgreSQL: the dialect gives `json`, which checks each write and keeps the text unchanged. `jsonb` changes the order of the keys and drops duplicate keys, so an event type of a host that needs `$type` as the first key can fail to read. A host selects `jsonb` only with the option.
- SQL Server: the dialect gives no JSON type, so the columns stay `nvarchar(max)`. The type `json` needs SQL Server 2025 or Azure SQL, and a host on such a server selects it with the option.
- MySQL: the dialect gives no JSON type, so the columns are `longtext`. The type `json` sorts the keys and drops duplicate keys, as `jsonb` does, so a host selects it only with the option.
- The stores write a document one time and read it whole, so a text type is faster: `json` parses each write, and `jsonb` also converts each read.

The indexes have the names of the model with no prefix. No index is on `Flags` alone, because a bit test cannot seek in it (D375). The due indexes have no filter, so each provider can use them: `IX_Inbox_Due` on `(Status, NextTryAtUtc, Sequence)` and `IX_Outbox_Due` on `(Channel, Status, NextTryAtUtc, Sequence)` (D104). `Sequence` is the last column, so the index gives the claim order. The other indexes are the indexes of section 3.1: the unique `(TenantId, Id)` of the inbox and `Id` of the outbox, `Flags`, `(TenantId, CreatedAtUtc, Id)`, `(TenantId, TargetKind, TargetId, CreatedAtUtc)`, and `SourceMessageId`. From phase 64, `IX_Inbox_Purge` and `IX_Outbox_Purge` on `(Status, LastTryAtUtc, CreatedAtUtc)` hold the columns of the purge, so the purge reads no pending row and no content. `IX_Outbox_Pending` on `(Status, Channel, MessageType, Flags, NextTryAtUtc)` holds each column of the pending count of all tenants of the channel page, so the count reads only the index (D385). The purge reads 2 ranges of the purge index for each final status, in the order `Done`, `Failed`, and `Cancelled`: first the rows with a try, `Status = @status AND LastTryAtUtc < @finishedBeforeUtc` in the order of `LastTryAtUtc`, and then the rows with no try, `Status = @status AND LastTryAtUtc IS NULL AND CreatedAtUtc < @finishedBeforeUtc` in the order of `LastTryAtUtc` and `CreatedAtUtc` (D521, D532).

### 4.2 Message format

- `AddAsync` writes the whole message with `MsgHatchJson`. The store takes the event or the envelope, the route trace, and its `$type` out of that document in C#, and writes them into their columns (D143, D318).
- To read a message, the store writes the document from the columns of the row with `Utf8JsonWriter`, and `MsgHatchJson` reads it (D176).
- A JSON column that is not valid JSON goes into the document as a JSON string. So an edited row gives the error of that row only, and an edited column cannot add a property to the document, for example a second `tenant`.

### 4.3 Publish tries

`RecordTryAsync` reads the stored `Sequence`, `TryCount`, and `Tries` of the message, and then writes with one `ExecuteUpdate`:

- With a stored `TryCount` that is not the try number minus 1, the try is already recorded, and the store changes nothing (D27). An id that is not stored gives `FailureTypes.NotFound`.
- Else the store appends the try to the JSON array in C#, and writes the array, the status, `TryCount`, `LastTryAtUtc`, `LastError`, the end of the lease, and the next due time, on the condition of the `Sequence` and the `TryCount` that it read, so the write is one seek of the primary key (D622).
- When another writer changed the row first, the write changes no row, and the store reads the row again.
- Stored tries that a person changed into invalid JSON give `FailureTypes.SerializationFailed`.

The cancel of an outgoing message does the same for each id: it reads the row of the tenant with its `Sequence`, checks in C# that the row is cancellable, appends the try of `PublishTry.Cancel` with the next try number, and writes on the condition of the `Sequence` and the `TryCount` that it read (D110). The condition of the `Sequence` makes the write one seek of the primary key, so the write locks only its row (D621). A write that found its row only through the id, the tenant, the status, and the lease got a plan of cost on SQL Server: a scan of `PK_Outbox` in the order of `Sequence`, or a seek of `IX_Outbox_Created` in the order of `Id`. Neither plan stops after its row. Two parallel cancels with the two plans locked their rows in opposite orders, and SQL Server ended one of them with the deadlock 1205 (checked fact).

The read of the cancel has no filter on the status or the lease (D622). A filter on the status permits a plan through an index that starts with `Status`, for example `IX_Outbox_Purge`. With `READ_COMMITTED_SNAPSHOT` off, which is the default of `CREATE DATABASE`, such a read locks the index entry and then waits for the row, and a write of the row locks the row and then needs the index entry. SQL Server ends one of them with the deadlock 1205 (checked fact).

The cancel of received messages reads the `Sequence` of each id of the list, and then writes all rows with one statement, on the condition of the `Sequence` values, the status, and the lease (D622). So a cancel needs 2 calls for each list, and an error cancels no message. The write reads the primary key, and in each checked plan of SQL Server it locked its rows in the order of `Sequence` (checked fact). So two parallel cancels do not lock rows in opposite orders. SQL Server does not guarantee this order. A write that found its rows through the ids and the tenant got plans with another order, and deadlocked with a parallel cancel (checked fact).

One deadlock stays possible on SQL Server: the claim statement of the dialect locks an entry of the due index and then the row, and a cancel locks the row and then the entry. SQL Server ended the claim in some runs and the cancel in others (checked fact). When the claim is the victim, the dispatch loop waits and claims again, so no message is lost. When the cancel is the victim, it gives a transient error, and the caller can call it again.

### 4.4 Claim pattern

A claim takes the due messages in the order of `NextTryAtUtc`, and then in the order of `Sequence` (D144). It has two forms.

The claim of the base package, with no claim statement, which the MySQL package also uses, because MySQL 8.4 has no `UPDATE ... RETURNING`:

1. A LINQ query reads the `Sequence` of the first due candidates: pending, due at `nowUtc`, in the claim order, at most the count that the claim still needs.
2. One `ExecuteUpdate` claims the candidates that are still pending and due. It sets `ClaimedDueAtUtc` to the due time before the claim, then a new `ClaimToken`, `ClaimCount` plus 1 (D515), and `NextTryAtUtc` and `LeaseUntilUtc` to the end of the lease (D103). The old due time comes first, because some databases, for example MySQL, apply the assignments from left to right.
3. When another dispatcher took a candidate first, the update changes fewer rows, and the store reads the next candidates, until it has the maximum count or no due message is left. So two parallel claims of 5 get 10 different messages.
4. The store reads the claimed rows by the `Sequence` of the candidates and the token, so the token needs no index. This read comes after the update, so each row has the new count.

The claim of a dialect is one statement with the quoted names of the model (section 4.8). On SQL Server:

```sql
UPDATE [msghatch].[Outbox] SET [ClaimedDueAtUtc] = [NextTryAtUtc], [ClaimToken] = @claimToken,
    [NextTryAtUtc] = @leaseUntilUtc, [LeaseUntilUtc] = @leaseUntilUtc,
    [ClaimCount] = [ClaimCount] + 1
OUTPUT inserted.*
WHERE [Sequence] IN (
    SELECT TOP (@maxCount) due.[Sequence] FROM [msghatch].[Outbox] AS due WITH (ROWLOCK, READPAST, UPDLOCK)
    WHERE due.[Status] = @pending AND due.[Channel] = @channel AND due.[NextTryAtUtc] <= @nowUtc
    ORDER BY due.[NextTryAtUtc], due.[Sequence])
```

1. The subquery reads the due index in the claim order, and stops after `maxCount` rows. `UPDLOCK` locks only these rows, and `READPAST` lets a parallel claim skip them. So two parallel claims get different messages.
2. An `UPDATE` of a CTE with the `TOP` puts a sort under the `TOP` as the Halloween protection, because the statement changes the key of the index that it reads. The sort reads and locks each due row, so a parallel claim got only 0 to 3 of 5 rows (checked fact of phase 18).
3. The status is a parameter. SQL Server cannot use a filtered index for a parameter, so a filtered due index made the subquery read each due row, and the parallel claim test failed some runs (checked fact of phase 48). The due index has no filter, and `Status` is a column of it.

On PostgreSQL:

```sql
UPDATE "msghatch"."Outbox" AS claimed SET "ClaimedDueAtUtc" = due."NextTryAtUtc", "ClaimToken" = @claimToken,
    "NextTryAtUtc" = @leaseUntilUtc, "LeaseUntilUtc" = @leaseUntilUtc,
    "ClaimCount" = claimed."ClaimCount" + 1
FROM (
    SELECT "Sequence", "NextTryAtUtc" FROM "msghatch"."Outbox"
    WHERE "Status" = @pending AND "Channel" = @channel AND "NextTryAtUtc" <= @nowUtc
    ORDER BY "NextTryAtUtc", "Sequence"
    LIMIT @maxCount
    FOR UPDATE SKIP LOCKED) AS due
WHERE claimed."Sequence" = due."Sequence"
RETURNING claimed.*
```

1. The subquery reads the due rows in the claim order, stops after `maxCount` rows, and locks them. `SKIP LOCKED` lets a parallel claim skip the locked rows and take the next due rows.
2. The subquery gives the due time before the claim to `ClaimedDueAtUtc`, and `RETURNING` gives each column of each claimed row after the claim. `FromSqlRaw` runs the statement with no composition.
3. When a parallel writer changed a locked candidate first, PostgreSQL checks the condition again on the new row, and the claim takes fewer rows.

After each form:

- The store sorts the claimed rows by `ClaimedDueAtUtc` and `Sequence`. The end of the lease is the next due time of a claimed message (D103).
- Each claimed row has `ClaimCount` after the add of 1: `OUTPUT inserted.*` on SQL Server, `RETURNING claimed.*` on PostgreSQL, and the second read of the base claim give the values after the update (D515).
- A claimed row that the code cannot read stays out of the result. A transient error keeps the row leased for a newer instance. A permanent error sets the status `Failed`, ends the lease, and writes `{ErrorName}: {message}` into `LastError`.
- When the claim takes fewer than `maxCount` rows, a query reads `MIN(NextTryAtUtc)` of the pending rows as `NextDueAtUtc`. Else `NextDueAtUtc` is now.

A release (D457, D462) runs one `ExecuteUpdate` for each group of messages with the same lease end, and for the inbox also the same tenant, on one store context. It sets `NextTryAtUtc` to `nowUtc` and `LeaseUntilUtc` to null, and subtracts 1 from `ClaimCount` (D515). Its filter has the lease end, the tenant of the inbox, and `ids.Contains(row.Id)`. A message with no lease end gives no update, because a filter on a null lease end matches a message that no claim has. The count is the sum of the changed rows.

The outbox claim first reads the latest state row of its channel. With a down row, it claims nothing, and returns the down state as `ClaimResult.Down` (D106). A state row is an EF Core insert on the key `(Channel, Version)`. When another caller added the version first, the insert fails on the key, the store reads that the version is stored, and gives false, so `ChannelState.ChangeAsync` reads the latest row again (D277). `TryStartChannelCheckAsync` reads the latest version, and then runs one `ExecuteUpdate` of that version with the condition `NextCheckAtUtc <= @now`, as the MongoDB store does. One statement with a subquery of the latest version does not run on MySQL, which refuses a subquery on the table of an `UPDATE` with the error 1093 (checked fact of phase 52).

### 4.5 Two parts and the tenant field

- `EntityFrameworkInboxStore` and `EntityFrameworkOutboxStore` are the dispatch stores. `For(key)` gives the tenant store of a key. `EntityFrameworkInboxStore.For(key, context)` gives the tenant store of the inbox in the transaction of the host (section 4.11).
- `AddAsync` of the inbox is an EF Core insert on the unique key `(TenantId, Id)`. When the insert fails and the key is stored, for example from a parallel caller, the store treats the add as done. Each other failed insert gives `FailureTypes.Unavailable`.
- `AddAsync` of the outbox adds a batch in one transaction, inside the execution strategy of the provider, one row after the other, so `Sequence` keeps the order of the batch. The batch first drops a second message with the same id. When a row has a stored id, the store rolls back, reads the stored ids, and adds the other rows in a new transaction, because some databases, for example PostgreSQL, end a transaction after an error.
- The other operations are LINQ: a query page with `OrderByDescending` and `Take`, a count with `GroupBy`, a retry and the cancel of a received message with `ExecuteUpdateAsync`, and a purge with `OrderBy`, `Take`, and `ExecuteDeleteAsync` for each range of section 4.1. An `ExecuteUpdate` sets a column only after each assignment that reads it, because MySQL applies the assignments from left to right: a retry first sets the new try limit and the claim count from the old status, and then the status (checked fact of phase 52). The retry sets `ClaimCount` to `TryCount` for a failed row, and keeps it for a pending row (D515). A query reads only the columns of a summary.

### 4.6 Subscription store

`MsgHatchSubscriptionDbContext` maps the table `Subscription` with the columns of section 3.6, in the same schema and with the same column rules and collation. It is a context of its own, because the core packages never reference `MsgHatch.Subscriptions`.

- The unique index `UX_Subscription_Owner` on the column `OwnerKey` stops a duplicate (D327). `OwnerKey` is a binary column of 32 bytes: the SHA-256 of `TenantId`, `MessageType`, `Level`, `CompanyId`, `UserId`, `Channel`, and `Recipients`, each as its UTF-8 byte count in 4 bytes little-endian and then its UTF-8 bytes. So two keys that differ only at the border of two values, for example `ab` and `c` against `a` and `bc`, give two hashes. The store calculates the hash in C# before each insert and each update, and writes an empty text for a missing tenant, company, user, or channel.
- The 7 key columns have 1,344 characters, and no MySQL index key can hold them in `utf8mb4`. On SQL Server, the declared key of the old index had 2,112 bytes, but a real key has at most 1,553 bytes, below the limit of 1,700 bytes, because an owner has a company id or a user id, never both (checked fact of phase 52). The hash has the same size on each provider.
- From phase 64, the indexes `IX_Subscription_Type` on `(TenantId, MessageType, Level)`, `IX_Subscription_Company` on `(TenantId, MessageType, CompanyId)`, and `IX_Subscription_User` on `(TenantId, MessageType, UserId)` are not unique, and serve the three levels of `FindForDeliveryAsync` (D385). A key with `Level` and a company or user id has 3,200 bytes on MySQL, more than the limit of 3,072 bytes, so the indexes of the companies and the users have no `Level`.
- `FindForDeliveryAsync` reads the companies and the users in batches of 1,000 ids of each list, with one query for each batch (D385). EF Core 10 gives each value of a list its own parameter, and SQL Server allows at most 2,100 parameters and SQLite at most 32,766, so before phase 64 a delivery to 40,000 users failed on SQLite with `FailureTypes.Unavailable` (checked fact). Only the first batch reads the default level, so each subscription comes one time. `EF.Parameter` sends a list as one JSON parameter, but the MySQL provider refuses it unless the host turns on its primitive collections, which its docs call a risk of a crash of MySQL Server (checked fact).
- The key compares bytes, which is the rule of the binary collations of the dialects. A host that sets a `TextCollation` that ignores case gets one owner for each spelling of an id.
- `AddAsync` checks the rules 2.4.1 to 2.4.3 of the subscription domain, and inserts the row with EF Core, in one serializable transaction (D385). Another row with the id, with the same owner, message type, channel, and recipient kind, or with an opt-out conflict of the rules 2.4.2 and 2.4.3 gives `FailureTypes.Conflict`.
- `UpdateAsync` is one `ExecuteUpdateAsync` with the id and the expected revision, and the check of the rules 2.4.2 and 2.4.3, in one serializable transaction. A changed row count of 0 gives `FailureTypes.Conflict` for a stored id, and `FailureTypes.NotFound` else. A change into the key of another row, or into an opt-out conflict, gives `FailureTypes.Conflict`.
- Of two parallel writes of one owner, the database can end one transaction with a deadlock, a serialization failure, or a unique key violation. The store then checks the rules again, and gives `FailureTypes.Conflict` for the row of the other write, or writes again, at most 5 times, after a random wait of 10 to 200 milliseconds before each new try (D523, D538). Each try runs in a gate that lets one try of a write run at a time in the process (D539). The store reads no provider error code for this, because SqlClient marks no deadlock as transient (checked fact of phase 64). The execution strategy of a provider can put the error into an `InvalidOperationException`, as Npgsql does for a serialization failure, which it marks as transient. The store treats this exception as the error inside it (checked fact of phase 65).
- `QueryAsync` reads one page with `Id` greater than the cursor, ordered by `Id`, with `Take(Limit)`. The filters are equality tests on the columns of the row, with `Kind`, `Channel`, and `Mandatory`, and no new index (D560). `CountAsync` groups by `MessageType` and `Level` (D377). The binary collation of the dialects gives the ordinal order of the id text. The test S16 checks it on SQL Server, PostgreSQL, and MySQL.
- `UseEntityFrameworkSubscriptionStore` shares `EntityFrameworkStoreOptions` with `UseEntityFrameworkStores` (D59), and registers its own pooled context factory.

### 4.7 Registry settings store

`EntityFrameworkRegistrySettingsStore` keeps the registry settings in `ChannelEntry` and `MessageTypeEntry` (section 4.20 of the design). `UseEntityFrameworkStores` registers it.

- A new entry, with the revision 1, is an EF Core insert. A failed insert of a stored name gives `FailureTypes.Conflict`.
- A change is one `ExecuteUpdateAsync` with the condition `Revision = @revision - 1`. A changed row count of 0 gives `FailureTypes.Conflict`.
- `GetEntriesAsync` sorts each list with the ordinal comparer, so each provider gives the same order.

### 4.7.1 Tenant registry store

`EntityFrameworkTenantRegistryStore` keeps the tenants in `TenantEntry`, `MsgHatchTenantEntry` on MySQL (section 1.12, D391). `UseEntityFrameworkStores` registers it.

- The entity `TenantEntryRow` has the key `Tenant` with at most 256 characters and the collation of the options, so with the binary collation of each dialect two ids that differ only in case are two rows. `GetTenantAsync` reads one row by the key.
- A new entry, with the revision 1, is an EF Core insert. A failed insert of a stored id gives `FailureTypes.Conflict`. A change is one `ExecuteUpdateAsync` with the condition `Revision = @revision - 1`, and a changed row count of 0 gives `FailureTypes.Conflict`.
- `GetTenantsAsync` sorts the rows with the ordinal comparer, so each provider gives the same order.
- The migration `Initial` of each provider package creates the table, and the SQLite migration of the unit tests has it too (section 4.9).

### 4.8 Dialect contract

A provider package implements `IEntityFrameworkStoreDialect` of the namespace `MsgHatch.Data.EFCore.Providers`, and gives it to the contexts with `UseEntityFrameworkStoreDialect` in the provider setup of its setup method (D318):

- `ProviderName`: the name of the EF Core provider that it serves, for example `Microsoft.EntityFrameworkCore.SqlServer`, `Npgsql.EntityFrameworkCore.PostgreSQL`, or `Microting.EntityFrameworkCore.MySql`. The startup validation fails when the provider of a context has another name.
- `TextCollation`: the default collation of the text columns, or null. The option `TextCollation` wins over it.
- `ClaimStatement(ClaimStatementNames names)`: the claim statement of one message table, or null for the claim of the base package. `ClaimStatementNames` has the table with its schema, the columns, and the placeholders of the parameters, each quoted with the names of the EF Core model and `ISqlGenerationHelper`. The base package gives each parameter the type of its column, and runs the statement with `FromSqlRaw`. The statement sets the same columns as the claim of the base package, and returns each column of each claimed row with its values after the claim. From phase 80, `ClaimStatementNames` has the required member `ClaimCount`, and the statement adds 1 to that column (D515). A dialect of a host that does not add the column to its statement still compiles and still claims, but each of its messages keeps the count 0, so its messages get no claim limit (D514).
- `JsonColumnType`: the type of each JSON column, or null for the text type of the provider. The option `JsonColumnType` wins over it (D323). It is a default property that gives null, so the dialect of a host still compiles.
- `ErrorCodeOf(DbException exception)`: the code of a database exception of the provider for the message of a store error, or null for no code (D490, section 1.6). It is a default method that gives `DbException.SqlState`, so the dialect of a host still compiles. The SQL Server dialect gives the error number, because SqlClient gives no SQLSTATE, and the MySQL dialect gives the number of `MySqlException.ErrorCode`. The PostgreSQL dialect keeps the default. An empty code counts as no code. `SqlException` does not override `SqlState`, and gives null. `PostgresException` and `MySqlException` override it (checked facts of phase 79).
- `FailureTypeOf(DbException exception)`: the error type of a database exception of the provider, or null for the built-in mapping (D322). It is a default method that gives null. The store gives it the `DbException` also when EF Core wraps it, for example in `DbUpdateException`.
- `HasSchemas`: false for a database with no schemas inside it, for example MySQL. Then each table and each history table of both contexts gets the prefix `MsgHatch` and no schema, and the startup validation fails when the option `Schema` is not the default `msghatch` (D326). It is a default property that gives true, and a part of the model cache key.

The contract does not expose the row types of the stores. The dialect object travels in the options of each context, so the stores and the subscription store of one host can use two providers.

### 4.9 Schema migrations

Only `MigrateMsgHatchAsync` of the base package changes the schema (D320). It applies the migrations of each registered MsgHatch context, `MsgHatchDbContext` and `MsgHatchSubscriptionDbContext`:

- Each context has a history table of its own in the schema of the options, `__StoreMigrations` and `__SubscriptionMigrations`, so the history of the host does not change. With no schemas, the history tables are `__MsgHatchStoreMigrations` and `__MsgHatchSubscriptionMigrations` in the database of the connection (D326). A history table that the host set in the provider setup stays.
- Run the migrations in one step before the hosts start, for example in a job of the CI/CD pipeline or with the example `examples/SchemaMigrator` (E-17 of D385). EF Core 10 locks the database during `MigrateAsync`, but on PostgreSQL the migration can create the schema before EF Core takes the lock, so two parallel migrations can fail. This is not tested. A call after a whole migration changes nothing. On MySQL, the provider takes the lock with `GET_LOCK('__{database}_EFMigrationsLock')`, and MySQL refuses a lock name with more than 64 characters. So the name of the database has at most 45 characters (checked fact of phase 52).
- An optional `Action<DbContextOptionsBuilder>` runs on top of the setup of the stores, for example `o => o.UseSqlServer(migrationConnectionString)`. The migration then uses that connection, and the stores keep theirs. On MySQL, the provider setup also needs the server version, for example `o => o.UseMySql(migrationConnectionString, ServerVersion.Parse("8.4.0-mysql"))`. MsgHatch never logs a connection string.
- `ScriptMsgHatchMigrations` gives an idempotent script of the migrations of each context. EF Core writes no idempotent script for SQLite. The script of PostgreSQL has no batch separator, and one command runs it. The script of MySQL runs each migration in a procedure between `DELIMITER` lines, so it needs the `mysql` client or another client that knows `DELIMITER`, and the right to create a procedure.
- With `RequireCurrentSchema`, the startup validation reads the history tables, and fails for the first migration that is not applied, with the names of the context and the migration. From phase 64, the option is true by default (D385). So a host calls `MigrateMsgHatchAsync` before the start of the host, and a tool that applies the migrations sets the option to false.

A provider package ships one migration of its context, `Initial`, which the EF Core tools generate (D510, D526). It creates each table and each index of the model, and has no hand-written SQL. A database that a version before 0.29.0 migrated with a core provider package, or before 0.27.0 with a subscription provider package, is not compatible, because its history table names migrations that this version does not have, and the new `Initial` fails on its tables (D601). The owner drops such a database, and `MigrateMsgHatchAsync` creates it again. A test never drops another database than its own test databases. The package depends on the package of its model with the exact range (D527, D543), because the model is in the base package and its only migration is in the provider package. A migration takes the schema and the collation of the options at run time:

- The migrations derive from `EntityFrameworkStoreMigration`, and the snapshot from `EntityFrameworkStoreModelSnapshot`, of the namespace `MsgHatch.Data.EFCore.Migrations`. Their code has `Schema`, `TextCollation`, and `JsonColumnType` in place of the schema, the collation, and the JSON type of the design time, and their classes are internal.
- The base package replaces `IMigrationsAssembly` of each context. It finds the migrations and the snapshot of the context in the migrations assembly, and gives them the schema, the collation, and the JSON type of the options. With no JSON type in the options or the dialect, the migrations get the type of a `string` with no length of the provider. So a context with another schema, collation, or JSON type has no pending model change, and `MigrateAsync` of EF Core 10 does not refuse it.
- The generator `StoreMigrationsCodeGenerator` of `tests/MsgHatch.Data.EFCore.Tests.Integration` writes this code. The test project of each provider package is the startup project of the EF Core tools, with an `IDesignTimeDbContextFactory` and a `DesignTimeServicesReference` to the generator. A new migration of the SQL Server package:

```powershell
dotnet ef migrations add Name --context MsgHatchDbContext --project src/MsgHatch.Data.EFCore.SqlServer --startup-project tests/MsgHatch.Data.EFCore.SqlServer.Tests.Integration --output-dir Migrations
dotnet ef migrations add Name --context MsgHatchSubscriptionDbContext --project src/MsgHatch.Subscriptions.Data.EFCore.SqlServer --startup-project tests/MsgHatch.Subscriptions.Data.EFCore.SqlServer.Tests.Integration --output-dir Migrations
```

A new migration of the PostgreSQL packages:

```powershell
dotnet ef migrations add Name --context MsgHatchDbContext --project src/MsgHatch.Data.EFCore.PostgreSql --startup-project tests/MsgHatch.Data.EFCore.PostgreSql.Tests.Integration --output-dir Migrations
dotnet ef migrations add Name --context MsgHatchSubscriptionDbContext --project src/MsgHatch.Subscriptions.Data.EFCore.PostgreSql --startup-project tests/MsgHatch.Subscriptions.Data.EFCore.PostgreSql.Tests.Integration --output-dir Migrations
```

A new migration of the MySQL packages. The design-time contexts give the server version, so the tools open no connection:

```powershell
dotnet ef migrations add Name --context MsgHatchDbContext --project src/MsgHatch.Data.EFCore.MySql --startup-project tests/MsgHatch.Data.EFCore.MySql.Tests.Integration --output-dir Migrations
dotnet ef migrations add Name --context MsgHatchSubscriptionDbContext --project src/MsgHatch.Subscriptions.Data.EFCore.MySql --startup-project tests/MsgHatch.Subscriptions.Data.EFCore.MySql.Tests.Integration --output-dir Migrations
```

The generator replaces each text literal of a dialect collation, `"Latin1_General_100_BIN2"`, `"C"`, and `"utf8mb4_bin"`, with `TextCollation`. A generated migration has no other literal with one of these texts. The design-time contexts set the option `JsonColumnType` to `json`, and the generator replaces the literal `"json"` with `JsonColumnType`. No other column has this type, so the literal marks only the JSON columns.

- A file `.editorconfig` with `generated_code = true` in each folder `Migrations` stops the analyzers on the generated code.
- The test "no pending model change" of each package fails when the model changes with no new migration. The test `GetMigrations_OfThePackage_IsOnlyInitial` of each provider unit test project fails when the package has another migration than `Initial`.
- The MySQL package replaces `IModelCustomizer` of its contexts. The customizer sets the character set `utf8mb4` on each table, because by default the provider writes `ALTER DATABASE` with the character set in each migration. It also makes each fixed-length text column `varchar`, because the provider maps the store type `char(36)` to `Guid`, and the snapshot model of the migrations then fails (checked facts of phase 52).

For a provider with no MsgHatch package, the host generates the migrations of the MsgHatch contexts in its own assembly, for example with `o => o.UseSqlite(connectionString, sqlite => sqlite.MigrationsAssembly("MyHost"))`, and `MigrateMsgHatchAsync` applies them unchanged. `tests/MsgHatch.Data.EFCore.Tests.Unit` keeps such migrations on SQLite in its folder `SqliteMigrations`.

### 4.10 Connections, versioning, and limits

- Each operation makes its own context through the pooled `IDbContextFactory` of its context, so the stores are thread-safe singletons (D130).
- A provider that is not relational fails the startup validation of `UseEntityFrameworkStores` and of `UseEntityFrameworkSubscriptionStore` with an `OptionsValidationException` that names the setup method and the provider, and each store call gives `FailureTypes.NotFound` (D175, D182).
- A store classifies an exception in the order of D141 and D322:
  1. A cancelled token gives `FailureTypes.OperationCancelled`.
  2. The classifiers of the host, `IExceptionClassifier<TContext>` with the context of the store as the client, in the order of their registration. `IExceptionClassifier<MsgHatchDbContext>` serves the inbox, the outbox, and the registry settings, and `IExceptionClassifier<MsgHatchSubscriptionDbContext>` serves the subscription store. A host adds one with `AddExceptionClassifier<MsgHatchDbContext, TClassifier>()`.
  3. `FailureTypeOf` of the dialect. The SQL Server dialect gives `FailureTypes.Rejected` for the numbers 229, 230, 262, and 18456, a missing permission or a failed login, and `FailureTypes.ValidationFailed` for 207, 208, 2628, and 8152, a missing column or table and a value that is too long. The PostgreSQL dialect gives `FailureTypes.Rejected` for the states `42501`, `28000`, and `28P01`, and `FailureTypes.ValidationFailed` for `42P01`, `42703`, and `22001`. The MySQL dialect gives `FailureTypes.Rejected` for the numbers 1044, 1045, 1142, and 1143, and `FailureTypes.ValidationFailed` for 1054, 1146, and 1406. So these errors are not transient.
  4. The built-in mapping: each other database failure gives `FailureTypes.Unavailable`, and a stored value that a person changed into an invalid value gives `FailureTypes.SerializationFailed`.
- The message of each such error is the name of the caught exception type and the code that `ErrorCodeOf` of the dialect gives for the database exception inside it, or its SQLSTATE with no dialect, for example `DbUpdateException (2627)` (D490, section 1.6).
- The base package references only `Microsoft.EntityFrameworkCore.Relational`, so the host adds the provider. The SQL Server package references `Microsoft.EntityFrameworkCore.SqlServer`. With version 10.0.15, it brings `Microsoft.Data.SqlClient` 6.1.7 and `System.Security.Cryptography.Pkcs` 10.0.13, which has no advisory (checked fact of phase 48). The PostgreSQL package references `Npgsql.EntityFrameworkCore.PostgreSQL`, 10.0.4 with Npgsql 10.0.4 in phase 49. The MySQL package references `Microting.EntityFrameworkCore.MySql`, 10.0.14 with `MySqlConnector` 2.6.2 in phase 52 (D325).
- The tests run the contract bases on SQLite (unit tests), on SQL Server with no dialect and the binary collation of the option, on SQL Server with the dialect on a database of the migrations, on PostgreSQL with no dialect and the collation of the database, on PostgreSQL with the dialect on a database of the migrations, on MySQL with no dialect and the binary collation of the option, and on MySQL with the dialect on a database of the migrations. The contract bases also run with the option `JsonColumnType`: `jsonb` on PostgreSQL, and `json` on SQL Server 2025 (D323). The integration tests run on SQL Server 2025 CU7, on PostgreSQL 18.7, and on MySQL 8.4.13: on the servers of `appsettings.Local.json`, for example the local containers dev-mssql, dev-postgres, and dev-mysql, or else in containers through Testcontainers (D180).
- PostgreSQL allows 100 connections by default, and Npgsql keeps a pool of up to 100 connections for each connection string. The test fixture gives each test database a pool of at most 10 connections. With the default pool, the parallel tests failed with the error 53300, "too many clients already" (checked fact of phase 49). Npgsql also keeps an idle connection for 300 seconds by default, which is longer than a run. So the server kept each connection of each test that ended until the end of the run, up to 83 client connections, and the dispatch signal tests at the end of a run sometimes failed with the error 53300. The pools of the test fixture close a connection after 1 second with no use, and a run then kept at most 29 client connections (checked fact of phase 64). The drop of a test database waits for a checkpoint of the server. On a local container, a checkpoint at that time took 36 seconds to sync its files, more than the default command timeout of 30 seconds of Npgsql. So the drop of the test fixture has a command timeout of 300 seconds (checked fact of phase 64). A host with many connection strings on one server sets `Maximum Pool Size` in the same way. MySQL allows 151 connections by default, so the MySQL test fixture also gives each test database a pool of at most 10 connections.
- The name of a MySQL test database starts with the prefix of D180 with no `_data_efcore`, for example `msghatch_subscriptions_mysql__`, because the migration lock allows at most 45 characters in the name of a database (section 4.9).
- A reset of a MySQL test database empties each table that has a row with `TRUNCATE TABLE`. After a `DELETE`, InnoDB keeps a deleted key as a delete-marked record, and two parallel inserts of that key took shared gap locks and deadlocked with the error 1213 (checked fact of phase 52). A store never deletes a channel state row. In a host, the deadlock can come only from two parallel inserts of a key that a delete removed, and it gives the transient `FailureTypes.Unavailable`.
- The schema and the collation are a part of the options of each context. So two hosts with two schemas in one process get two models.
- One delete statement of a purge deletes at most 1,000 rows, and commits alone. A range repeats its statement until a statement deletes fewer rows than its count, and the purge ends at `maxCount` or after the last range. An error of a statement is the result of the purge, the rows of the statements before stay deleted, and the caller repeats the purge. SQL Server changes the row locks of one statement to a table lock at about 5,000 locks of one index, and 1,000 rows stay below that (D521).
- The plans of the 6 delete statements of a purge, with 10,000 finished rows and current statistics (checked facts of phase 80). The statement of SQL Server and of PostgreSQL deletes the rows of an `IN` subquery with `TOP(@p)` or `LIMIT @p`, and the statement of MySQL is one `DELETE` with `ORDER BY` and `LIMIT`:
  - MySQL 8.4.13: each statement is a range of the purge index, with no filesort. With `ORDER BY CreatedAtUtc` only, a range with no try has a filesort, because MySQL sees no constant in `IS NULL` (D532). The old statement with `COALESCE` had a filesort of a full scan.
  - SQL Server 2025: each subquery is `Top` over an `Index Seek` of the purge index, with no sort, also with `ORDER BY CreatedAtUtc` only. For the outbox at 10,000 rows, the `IN` join reads the table with a `Hash Match` and an `Index Scan` of `IX_Outbox_Created`. At 1 million rows, the join is `Nested Loops` with a `Clustered Index Seek` of the key, and the plan has no scan. The `Sort` operators of that plan sort the deleted rows for the `Index Delete` of each other index, and do not sort the range.
  - PostgreSQL 18.7: the planner reads a table of 10,000 rows with a bitmap scan of `IX_Outbox_Pending`, a `Sort`, and a `Seq Scan` of the `IN` join. At 100,000 rows, a range with a try reads `Index Scan` of the purge index with no sort, and the join still has a `Seq Scan`. At 1 million rows, each statement is `ModifyTable` > `Nested Loop` > `Aggregate` > `Subquery Scan` > `Limit` > `Index Scan` of the purge index > `Index Scan PK_Outbox`, with no sort and no sequential scan, also for a range with no try. With no sort, no sequential scan, and no bitmap scan, each subquery is an `Index Scan` of the purge index with no sort. With `ORDER BY CreatedAtUtc` only, the plan of a range with no try fails this rule (D532, D533).

### 4.11 The inbox in the transaction of the host

An app with its own `DbContext` adds an event to the inbox in the transaction of that context, which is the transactional outbox pattern (D331 to D333).

- The app maps the inbox in `OnModelCreating` of its context with `modelBuilder.MapMsgHatchInbox(this)`. The entity type has the table, the columns, the key, and the indexes of the inbox of `MsgHatchDbContext`, because both contexts map it with the same code. The table is excluded from the migrations of the app, so the migrations of the provider packages own it, and `MigrateMsgHatchAsync` creates it (D320).
- The schema or the prefix, the UTC kind of the times, the collation, and the JSON type go on the inbox entity type only, so the other tables and the conventions of the app do not change. Each column of the inbox has an explicit name, so a naming convention of the app does not rename it. `CustomizeEntity` of the dialect changes the inbox for its provider: on MySQL, a text of a fixed length is `varchar`. The character set of MySQL stays out of the inbox of the app, because only a migration uses it.
- The generic setup method, for example `UseEntityFrameworkPostgreSqlStores<AppDbContext>(connectionString)`, registers the stores and their own contexts as the method with no type parameter does. With `ConfigureDbContext`, it gives the context of the app the MsgHatch options and the dialect of the store contexts, and the interceptor of the wake.
- The inbox tenant store is scoped (D332). Its `AddAsync` adds the row to the scoped context of the app, and does not save. The `SaveChangesAsync` of the app writes the inbox row with the rows of the app, in the transaction of the app or in the transaction of the save. With no save, nothing is stored. An id that is stored fails the save with the `DbUpdateException` of EF Core, on the unique key `(TenantId, Id)`, so the rows of the app are not stored a second time either. A second add of an id that the context tracks adds nothing more. Each other member of the tenant store, and the inbox loop, use the store contexts.
- The interceptor wakes the inbox loop (D333). After a save that wrote an inbox row, it notifies `DispatchTopic.Inbox`: after the save with no transaction of the app, or else after the commit of that transaction. A failed save, a rollback, or a save with no inbox row notifies nothing. It reads the added inbox rows with no detection of changes. A notify error logs the Warning 2700. A commit of the `DbTransaction` outside EF Core, or an ambient transaction, gets no wake after the commit, so the loop finds the row at its next poll. The notify of the pipeline after the add stays, and costs at most one empty claim.
- The startup validation fails when the context of the app is not a scoped service, when its provider is not relational, when its model has no inbox, and when it uses another server or database than the store contexts. The check compares `DataSource` and `Database` of the two connections, and opens no connection.
- The base package has the same generic method, `UseEntityFrameworkStores<TContext>(configure)`, for a provider with no provider package. The context of the app gets the dialect of `configure`.

### 4.12 Dispatch signal on PostgreSQL

`UsePostgreSqlDispatchSignal()` of the PostgreSQL package selects `PostgreSqlDispatchSignal`, which wakes the dispatch loops of each host that uses the same database, also on another machine (D334). Section 4.9 of the design describes it. From phase 64, `UsePostgreSqlDispatchSignal(dataSource)` takes an `NpgsqlDataSource` of the host instead of the connection string of the stores (D385).

- One connection of the signal runs `LISTEN msghatch_dispatch`. `NotifyAsync` runs `pg_notify` on the same channel in the background, with the payload `{sender}:{topic}`. The channel name is fixed, as the collection `msghatch_signals` of MongoDB is. So two MsgHatch systems in one database wake each other, which costs one empty claim.
- The signal needs no table, no trigger, and no migration. With the inbox in the transaction of the app, the interceptor of section 4.11 notifies after the commit of the app.
- The signal has no options. It uses the connection string of the PostgreSQL store contexts, so the startup validation fails when the EF Core stores are not on PostgreSQL.
- The listening connection needs a session of its own on the server. A pooler in transaction mode, for example PgBouncer, does not support `LISTEN`. The connection has no multiplexing. It has the `Keepalive` of the connection string, or else 30 seconds, so a firewall that drops idle connections keeps it open. It has the `Timeout` of the connection string, or else 5 seconds, so a stop of the host waits at most that time for a connect that the server does not answer (D461).

## 5. MongoDB stores

`MsgHatch.Data.MongoDb` keeps the inbox, the outbox, the state rows of the channels, and the registry settings in one MongoDB database through the official driver `MongoDB.Driver` (D121). `UseMongoDbStores(o => o.ConnectionString = "mongodb://127.0.0.1:27017")` selects them. `MsgHatch.Subscriptions.Data.MongoDb` adds the subscription store with `UseMongoDbSubscriptionStore()`.

### 5.1 Options and collections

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
| `MsgHatchTenantEntry` | One document for each tenant of the tenant registry, with the tenant id as `_id` (section 1.12) | Only `_id` |
| `msghatch_signals` | One document for each notification of the dispatch signal of section 5.9, with `topic`, `sender`, and `createdAtUtc` as a BSON date (D304) | `IX_msghatch_signals_Created` on `createdAtUtc`, a TTL index of one minute |

- A store creates the indexes of its collection before its first operation, one time for each database in the process. The creation is idempotent, so two processes can do it at the same time. A failed creation is tried again at the next operation.
- A collection that a person drops while the process runs comes back at the next write with only the index `_id_`. It gets its indexes again at the next start of the process (F-9 of D385). MongoDB 8.3.7 gives no error, also no `NamespaceNotFound`, for a find, an update, a delete, an aggregation, a count, or an insert on a dropped collection, so the store cannot see the drop (checked fact of phase 65).
- Each collection reads the primary and writes with the write concern `majority` and the `WriteTimeout` as `wtimeout`, whatever the client of the host sets (F-1 of D385, D536). So a claim reads the state of the last write, and an update gives its counts. A write that the majority does not confirm in the `WriteTimeout` gives a write concern error, and the server can keep such a write on the primary. With the write concern `w: 0`, the driver 3.14.1 throws `NotSupportedException` at a read of `MatchedCount` or `DeletedCount` (checked fact of phase 65).
- The claim index has `_id` as its last key. On MongoDB 8.3.7, a claim with the index on `(channel, delivery.nextTryAtUtc.t)` only has a `SORT` stage that reads each due document, and with `_id` as the last key, the plan stops after the `LIMIT` with no sort (checked fact of phase 19).
- The purge index has `_id` as its last key too. On MongoDB 8.3.7 with 1,000 finished documents, the find of the purge has the stages `LIMIT`, `PROJECTION_DEFAULT`, and `SORT_MERGE` of 3 `IXSCAN` stages of the purge index, one for each final status, with no `FETCH`, no `SORT`, and no `COLLSCAN`. With the index on `(delivery.status, delivery.finishedAtUtc.t)` only, the plan has a `SORT` stage after a `FETCH` (checked fact of phase 80).
- No collection keeps a schema version of the store. Each message document has `schemaVersion` and `contentVersion`, and each index has a name, so a later version can change an index by its name.

### 5.2 Message format

`AddAsync` writes the whole message with `MsgHatchJson`, and converts that JSON document into one BSON document with the same names (D184):

- An object becomes a BSON document, an array a BSON array, and a string, a boolean, or null its BSON value. So the event, the envelope, and the route trace with its `$type` stay sub-documents that a person can read and edit in the tools of MongoDB.
- A number becomes a 32-bit or a 64-bit integer when it is one, and else a `Decimal128` with the digits of its text, so `19.90` comes back as `19.90`. A number with more than 34 significant digits gives `FailureTypes.SerializationFailed`, because `Decimal128.TryParse` does not round it (checked fact of phase 19).
- Each time of the delivery state, of a publish try, of a channel state, of a registry entry, and of a subscription is the sub-document `{ d, t }` (D185). `d` is the BSON date cut to the millisecond, for the tools, the date operators, and a TTL index. `t` is the number of UTC ticks of 100 nanoseconds, the exact time. Each filter, sort, and index uses `t`, and a read takes `t` only. A person who edits a time changes `t`.
- `_id` is an ObjectId with the creation time of the message, in seconds, and the counter of the driver (D187). A store never reads the clock (section 1.6), so the time of the ObjectId comes from `CreatedAtUtc`. The counter increases in each process, so the ObjectIds of the adds of one process in a row increase.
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

### 5.3 Publish tries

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

### 5.4 Claim pattern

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

### 5.5 Two parts and the tenant field

- `MongoDbInboxStore` and `MongoDbOutboxStore` are the dispatch stores. `For(key)` gives the tenant store of a key.
- The tenant is the field `tenant`, with null for no tenant. A unique index treats null as one value, so the store needs no empty text for no tenant.
- `AddAsync` is one unordered `insertMany` with no transaction, which skips each document whose key is stored (D186). So a second add of a key changes nothing, also from a parallel caller, and the stores work on a server with no replica set. A server failure can store a part of a batch. The next add of the same messages adds the rest.
- A query is one `find` with the filters, the sort `delivery.createdAtUtc.t` descending and `delivery.id` descending (D112), and a projection with no content. A limit below 1 gives `FailureTypes.ValidationFailed`, because MongoDB reads each document for the limit 0 (D385). A retry is one `updateMany` with a pipeline that gives a failed message new tries with `$cond` (D111).
- A purge reads the ids of up to `maxCount` finished documents with one `find` through the purge index: the 3 final statuses, `delivery.finishedAtUtc.t` below the ticks of the limit, the sort `delivery.finishedAtUtc.t` and then `_id`, and the projection `_id`. Then it deletes the documents of these ids that are still finished (D128, D520). The stores have no step for the data of a version before 1.0.0, because the owner wipes that data before the release (D520). A count is one aggregation with `$group` by the message type, the channel, the status, and the test flag, and `$min` of the due time of the pending documents (D164).

### 5.6 Subscription store

`MongoDbSubscriptionStore` of `MsgHatch.Subscriptions.Data.MongoDb` keeps one document of the collection `MsgHatchSubscription` for each subscription (D78, D149):

- The document has the subscription id as `_id`, and the fields of section 3.6 with camelCase names: `revision`, `tenant`, `level`, `company`, `user`, `type`, `kind`, `channel`, `settingsType`, `settingsVersion`, `settings`, `recipients`, `namedUsers`, `mandatory`, `createdAtUtc`, and `lastModifiedAtUtc`. A missing tenant, company, user, or channel is null.
- `settings` is the JSON of `ChannelSettingsJson` converted into a BSON sub-document (D184), `namedUsers` is an array of user ids or null, and each time is `{ d, t }` (D185).
- The unique index `UX_MsgHatchSubscription_Owner` on `(tenant, type, level, company, user, channel, recipients)` stops a duplicate, and also serves `FindForDeliveryAsync`. A unique index treats null as one value, so a second default subscription of one message type, channel, and recipient kind collides with the first.
- `AddAsync` is an `insertOne` in a transaction. A duplicate key, of the id or of the owner index, gives `FailureTypes.Conflict`.
- `UpdateAsync` is one `replaceOne` with the tenant, the id, and the expected revision, in a transaction. No matched document gives `FailureTypes.Conflict` for a stored id, and `FailureTypes.NotFound` else. A change into the key of another document gives `FailureTypes.Conflict`.
- The transaction of a create or an update checks the rules 2.4.2 and 2.4.3 of the subscription domain (D385). It first increments `writes` of the guard document of the tenant, the message type, and the owner in the collection `MsgHatchSubscriptionGuard`, with an upsert. The guard has the `_id` `{ tenant, type, level, company, user }`. Of two parallel transactions of one owner and message type, MongoDB ends the second one with a write conflict, and `WithTransactionAsync` of the driver runs it again, where it reads the first write and gives `FailureTypes.Conflict`. Without the guard, two transactions that insert two different documents do not conflict, so both can pass the check (checked fact: a run with no guard broke the rule in 1 of 10 runs). A transaction that gives an error ends with no change.
- MongoDB has transactions only on a replica set or a sharded cluster. Before its first write, the store asks the server with `hello`. It reads a reply with `setName` (a replica set), with `msg: "isdbgrid"` (a router of a sharded cluster), or with `serviceId` (a load balancer) as a server with transactions. On a standalone server, a create or an update gives `FailureTypes.Unavailable`, with a message that names the replica set, and the store asks again at the next write. The reads and the delete need no transaction.
- The transaction commits with the write concern `majority` and the `WriteTimeout`, because a write in a transaction ignores the write concern of its collection (D536). The driver tries a commit with an unknown result again for up to 120 seconds, and each try waits at most the `WriteTimeout`. So a create or an update can take up to 120 seconds when the majority is not available, and the token of the call ends it sooner. This is the behavior of the driver 3.14.1 from a read of its source, and no probe checked it. A write that the limit ends can be stored on the primary, so a repeat of it gives `FailureTypes.Conflict`.
- `QueryAsync` finds with `_id` greater than the cursor, the sort `{ _id: 1 }`, and the limit. The filter has an equality test for each given field, with `kind`, `channel`, and `mandatory`, and no new index (D560). `CountAsync` is an aggregation with `$match` and `$group` on `type` and `level` (D377). `_id` is the id text in the format D, so the order is the ordinal order of the text.
- `UseMongoDbSubscriptionStore` shares `MongoDbStoreOptions` and the `IMongoClient` with `UseMongoDbStores` (D59). A value in code in both setup methods fails the startup validation, and the message names both methods (D150).

### 5.7 Registry settings store

`MongoDbRegistrySettingsStore` keeps the registry settings in `MsgHatchChannelEntry` and `MsgHatchMessageTypeEntry` (section 4.20 of the design). `UseMongoDbStores` registers it.

- A document is `{ _id: "Email", displayName, description, enabled, revision, lastModifiedAtUtc: { d, t } }`. A message type document also has `disabledChannels` as an array of channel names.
- A new entry, with the revision 1, is an `insertOne`, and a stored name gives `FailureTypes.Conflict`. A change is a `replaceOne` with the condition `revision: revision - 1`, and no matched document gives `FailureTypes.Conflict`.
- `GetEntriesAsync` sorts each list with the ordinal comparer. A field with another BSON type or an invalid name gives `FailureTypes.SerializationFailed`.

### 5.7.1 Tenant registry store

`MongoDbTenantRegistryStore` keeps the tenants in `MsgHatchTenantEntry` (section 1.12, D391). `UseMongoDbStores` registers it.

- A document is `{ _id: "north", displayName, description, revision, lastModifiedAtUtc: { d, t } }`. The tenant id is `_id`, so `GetTenantAsync` is a `find` on `_id` with the index `_id_`, and two ids that differ only in case are two documents.
- A new entry, with the revision 1, is an `insertOne`, and a stored id gives `FailureTypes.Conflict`. A change is a `replaceOne` with the condition `revision: revision - 1`, and no matched document gives `FailureTypes.Conflict`.
- `GetTenantsAsync` sorts the entries with the ordinal comparer. A field with another BSON type or an invalid tenant id gives `FailureTypes.SerializationFailed`.

### 5.8 Connections, errors, and limits

- The stores share one `IMongoClient`, which pools the connections, so they are thread-safe singletons (D130).
- The stores need MongoDB 5.0 or later (F-10 of D385).
- A refused permission or login gives `FailureTypes.Rejected`: the codes 13 (`Unauthorized`) and 18 (`AuthenticationFailed`), and a `MongoAuthenticationException`. A document that the validator of a collection refuses, the code 121 (`DocumentValidationFailure`), gives `FailureTypes.ValidationFailed`. The dispatcher does not try these errors again (F-10 of D385).
- Each other server failure gives `FailureTypes.Unavailable`, also a server that the driver cannot select in its timeout. With the default settings of the driver, each failed login gives `FailureTypes.Rejected`. With a `serverSelectionTimeoutMS` below the heartbeat interval of the driver, 10 seconds by default, a failed login after the first can come as that timeout, which has no login error inside, so it gives `FailureTypes.Unavailable` (checked fact of phase 65). A field with another BSON type, a missing field, an invalid name, or invalid JSON gives `FailureTypes.SerializationFailed`. A cancelled token gives `FailureTypes.OperationCancelled`.
- A write concern error gives `FailureTypes.Unavailable` with the name of the exception and its code, for example `MongoWriteConcernException (64)` (D490, D536). The code comes from the `writeConcernError` of the reply, because the `Code` of a `MongoWriteConcernException` is -1. An add, a record of a try, and a complete are safe to repeat. A claim that ends with such an exception gives its documents back (D537). The local server refused the fail point `failCommand`, so no integration test covers a write concern error, and the unit tests with a doubled collection are the proof (D524).
- The message and registry stores use no transaction and no change stream, so they work on a server with no replica set. The subscription store of section 5.6 and the dispatch signal of section 5.9 need a replica set. The integration tests run on MongoDB 8.3.7: on the server of `appsettings.Local.json`, for example the local container dev-mongo, a replica set with one member, or else in a container of the image `mongo:8.3` through Testcontainers, also as a replica set with one member (D183).

### 5.9 Dispatch signal

`UseMongoDbDispatchSignal()` selects `MongoDbDispatchSignal`, which wakes the dispatch loops of each host that uses the same database, also on another machine (D303). Section 4.9 of the design describes it.

- One change stream on the database of the stores sees each insert into `MsgHatchInbox`, `MsgHatchOutbox`, and `msghatch_signals`. A filter of the server gives only the inserts, and only the fields `ns.coll`, `fullDocument.channel`, and `fullDocument.topic`. The stores keep each tenant in the same database (section 5.5), so the watch sees the messages of each tenant.
- The signal adds a topic only for the name of the inbox topic or of the topic of a valid channel, with the check of the RabbitMQ and PostgreSQL signals (F-8 of D385). So a foreign document in `msghatch_signals` wakes no wait, and an outbox document with a channel name that is not valid does not end the watch.
- `NotifyAsync` inserts the topic into `msghatch_signals` in the background (D304). The TTL index deletes a document about one minute later, so the collection stays small.
- A change stream needs a replica set, for example a replica set with one member. The message and registry stores work with no replica set.
- The signal has no options. It uses the `IMongoClient` and the `DatabaseName` of `UseMongoDbStores`, so the startup validation fails with no `UseMongoDbStores`.

## 6. A store for another storage

A consumer can write a store for another storage. Do these steps:

1. Implement each role of the dispatch store of each side (section 1.1) and its method `For(TenantKey key)`, or two classes on one storage.
2. Keep the tenant, the flags, the versions, and the tries of each message in fields that a query can read.
3. Write and read each message with `MsgHatchJson`, and each subscription setting with `ChannelSettingsJson`.
4. Make `ClaimDueAsync`, `RecordTryAsync`, `ReleaseAsync`, `RetryAsync`, and `CancelAsync` atomic in your storage. Add 1 to `ClaimCount` in the operation of the claim, subtract 1 in the operation of the release, and write the count of `DeliveryState.RetriedAt` in the retry (section 1.5, D515). A store that keeps the count 0 gives its messages no claim limit (D514). Keep the channel states as insert-only rows with a unique key on the channel and the version, and add each row with `ChannelState.Change` or `ChangeAsync` (section 1.10).
5. Register the store with `UseInboxStore`, `UseOutboxStore`, `UseInboxDispatchStore`, and `UseOutboxDispatchStore`, with `UseSubscriptionStore`, or with `UseRegistrySettingsStore`. The first resolve of a dispatch store with a missing role throws `InvalidOperationException` (D551).
6. Add one subclass of each contract base class, which gives each role of the store to the base, for example `OutboxStoreTestsBase<TStore>` with `StoreRoles.OfOutbox(store)`, `SubscriptionStoreTestsBase<TStore>`, `RegistrySettingsStoreTestsBase<TStore>`, and `TenantRegistryStoreTestsBase<TStore>` (section 5.5 of the design).
7. Keep a schema version in your storage, and a golden-file sample for each released version of your own types.
8. Implement `CheckHealthAsync` of `IStoreHealthCheck` on the two dispatch stores, with a read of the storage that changes no message (section 1.13).
9. For one storage for each tenant, call `UseStorageForEachTenant` with the four parts of the storage of each key, in place of the four methods of step 5 (section 1.11).

The in-memory stores of `MsgHatch` follow each rule and pass each contract base class, so they are the reference implementation (D119).

## 7. Attachment files

The attachment store keeps the files of the email attachments, and the outbox keeps only the key of each file (D604). The contract `IAttachmentStore` is in `MsgHatch`, with `InMemoryAttachmentStore` for the tests. `UseFileAttachmentStore(rootPath)` of `MsgHatch.Data.FileSystem` selects `FileSystemAttachmentStore` on the local file system. Section 4.10 of the design has the attachments of an email.

### 7.1 Rules for each attachment store

- The files belong to the whole system, so the store is one thread-safe singleton with no `For(TenantKey key)`. The tenant is a parameter of the save and a part of the key.
- A store reads the clock only for the write time of a new static version (section 7.6). The email composer gives the creation time of the received message to the save, and the delivery management gives the cutoff to the purge.
- A store returns a `Failure` for each failure, and does not throw.
- `UseAttachmentStore<TStore>()`, or its factory overload, registers the store with its logging wrapper. A second selection gives the setup error of D62.
- The root must be the same storage for each process that composes and each process that sends. Hosts on two machines with one outbox need a shared volume.
- `AttachmentStoreTestsBase<TStore>` of `MsgHatch.Tests.Unit` holds the use cases. A store for another storage gets them with one subclass, and keeps the key pattern of section 7.2, because the stored email holds the key.

### 7.2 Layout of the keys

```
{RootPath}/
├── {yyyy-MM-dd}/
│   ├── no-tenant/{sha256}
│   └── tenants/{tenant name}/{sha256}
└── static/
    ├── shared/[{company folder}/]{language}.{name}/{n}
    └── tenants/{tenant name}/[{company folder}/]{language}.{name}/{n}
```

- The key is `{yyyy-MM-dd}/{tenant folder}/{sha256}`, with `/` between its parts on each operating system (D605). The day is the UTC day of `CreatedAtUtc` of the received message. The tenant folder is `no-tenant`, or `tenants/{tenant name}` with the escape of the message files (section 2.2). The hash is the SHA-256 of the bytes in 64 small hex letters, with no extension.
- The day of a received message stays the same for each inbox retry, so a retry finds its files and writes nothing. The same bytes of two events of one day and one tenant share one file.
- A key holds no personal data. The file name of the host is only in the envelope, and never becomes a path.
- The key of a static version is `static/{store}/{company folder?}/{language}.{name}/{n}` (D615, section 7.6). The store is `shared` or `tenants/{tenant name}`, and the company folder and the language have the escape of the tenant folder. The name has the rule of the static files of the templates: small letters, digits, `-`, and `_`, and one `.` before an extension of small letters and digits, from the internal source `src/Shared/StaticFileNames.cs`. The version `n` has ASCII digits from `1`, with no `0` in front.
- The internal source `src/Shared/AttachmentKeys.cs` makes and checks the keys. `MsgHatch` and `MsgHatch.Data.FileSystem` compile it, so the two stores have one pattern.
- The file store checks each path before a write. A tenant name whose escaped form has more than 255 characters gives `FailureTypes.ValidationFailed`, as for the message files (section 2.1).

### 7.3 Save

- `SaveAsync` hashes the bytes. When the file of the key exists, it gives the key at once and writes nothing.
- Else the file store writes the bytes to a temporary file `{32 hex digits}.tmp` in the folder of the day and the tenant, sends it to the disk with `Flush(flushToDisk: true)`, and gives it the name of the key with `MessageFiles.TryCreate` (D312). A create that finds the file of another caller is a success, because the same name has the same bytes. So a reader never sees half a file.
- The save never creates the root folder (D619). A missing root folder gives `FailureTypes.Unavailable`, so a volume that is not mounted gets no file that the process that sends cannot find. The save creates each missing folder of the path below the root.
- A stop of the process or a failed write can leave a temporary file. The purge of its day deletes it.
- A file system failure gives `FailureTypes.Unavailable`, with the fixed sentence of the file store (section 1.6).

### 7.4 Read

- `OpenReadAsync` accepts only a key of the patterns of section 7.2, with each segment checked: a day of the form `yyyy-MM-dd`, `no-tenant`, or `tenants` and an escaped tenant name of small letters, digits, `-_~%^`, and `%2E` for a dot, and a hash of 64 small hex letters, or `static`, the store, an escaped company folder, the escaped language and the name of a static file, and a version. A key with `..`, a rooted key, or another pattern gives `FailureTypes.ValidationFailed` with no file access, so a changed row of the outbox cannot point outside the root. The error and the log do not name such a key.
- A missing root folder gives `FailureTypes.Unavailable`, because the folder is often a volume that is not mounted, and a retry can succeed. A missing file gives `FailureTypes.NotFound`, for example a file that a purge deleted.
- The read opens the file with `FileShare.Read | FileShare.Delete`, so two sends can read one file at the same time, and a delete of the file succeeds while a send reads it.
- The email transport checks the length of each stream against the envelope, and disposes the stream after the send (D611).

### 7.5 Purge

- `PurgeAsync(cutoffUtc)` deletes each folder of the root whose name is a day `yyyy-MM-dd` that ends at or before the cutoff, with all its files, and skips each other name. It gives the number of the deleted day folders. With no root folder, it gives `FailureTypes.Unavailable`, as each other operation does (D619).
- A failed delete gives `FailureTypes.Unavailable`, and the next purge deletes the rest.
- The in-memory store removes the keys of each such day, and counts the days.
- `IDeliveryCommands.PurgeAsync` gives the cutoff: the earlier of `finishedBeforeUtc` and the time minus 31 days, which is the longest `Expiry` that the retry options allow and 1 day (D608, D623, section 4.19 of the design). So a deleted day holds no file of an email that can still go out.
- A tool of the host can delete a day folder by its name in the same way.
- The purge skips the folder `static`, because its name is no day, and then purges the static versions of section 7.6 with the same cutoff.

### 7.6 Static versions

- `SaveStaticAsync(source, content)` saves a version of a static file of the template stores (D615). The folder of the versions is `static/{store}/{company folder?}/{language}.{name}`, and an `AttachmentSource` with an empty language, an empty company, or a name that breaks the rule gives `FailureTypes.ValidationFailed` with no file access.
- The file store reads the highest version number of the folder, and skips each name that is no version, for example `03` or a temporary file. It compares the SHA-256 of the content with the SHA-256 of that version. The same hash gives the key of that version, and writes nothing.
- Else it creates version n+1 with `MessageFiles.TryCreate` (D312), and gives the temporary file the time of `TimeProvider` as its write time before the link or the move. The link on Linux and the move on Windows keep the time (checked facts). A create that finds the file of another process reads the highest version again, at most 3 times, and then gives `FailureTypes.Unavailable`. So two processes that save one new content at the same time get one version.
- The store keeps the SHA-256 of each version file in a cache of the process, by the full path, because the store never changes a version file. After a delete of a folder by hand, a running process still has the old hashes, so restart each process that composes. A second store on the same root reads the hash of a version that it did not write from the file.
- `PurgeAsync(cutoffUtc)` deletes in each folder of the versions each version whose next version has a write time at or before the cutoff (D616), and removes its hash from the cache. The highest version always stays, so a number never comes back. It also deletes each temporary file `*.tmp` of the folder with a write time before the cutoff. `DeletedAttachments.StaticVersions` gives the number of the deleted versions.
- The last version of a source that the template store no longer has stays, with the comment `ponytail: the last version of a removed source stays; delete its folder by hand, and restart the processes that compose`.
- The in-memory store keeps the versions of each folder in a list under one lock, with the same numbers, hashes, write times, and purge rule.
