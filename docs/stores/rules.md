Part of the [MsgHatch store guide](../stores.md).

# 1. Rules for each store

The rules of the registry settings are in [section 1.9](registries.md#19-rules-for-each-store), the rules of the tenant registry are in [section 1.12](registries.md#112-rules-for-each-store), and the rules of the attachment stores are in [section 7.1](attachments.md#71-rules-for-each-attachment-store).

## 1.1 Two parts on one storage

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

## 1.2 The tenant field

Each stored message keeps its tenant in a field of its own (D114):

- The tenant store of a key reads and writes only the messages of its tenant.
- A message with another tenant than the key of the tenant store gives `FailureTypes.ValidationFailed`, and the store adds nothing of the batch.
- The dispatch store claims the messages of all tenants. Each claimed message keeps its tenant.
- The key of a received message is its tenant and its id, because each caller gives the message id. Two tenants can give the same id.
- The id of an outgoing message is unique, because `DeterministicId` uses the tenant (section 4.8 of the design).

## 1.3 The message format

A store writes and reads whole messages with `MsgHatchJson` (D143):

- `MsgHatchJson` writes a whole `ReceivedMessage` or `OutgoingMessage` as one JSON document. It uses camelCase names and enum values as strings (D23), and it writes null values.
- It reads the document back as the closed type of the content type and version, for example `OutgoingMessage<EmailMessage>`. The registry `IContentTypeRegistry` gives that type.
- It writes a route trace with the discriminator property `$type`, for example `"$type": "Trace:Subscription@1"`.
- A store serializes one time, with the serializer of its storage. The pipeline does not serialize (section 4.11 of the design).

## 1.4 The publish tries

An outgoing message keeps the full history of its publish tries (D27):

- `RecordTryAsync` adds the try, sets `TryCount`, `LastTryAtUtc`, `LastError`, and the status, and ends the lease, in one atomic operation.
- `PublishTry.StatusAfter(nextTryAtUtc)` gives the status, and `PublishTry.ErrorText()` gives the text of `LastError`. So each store uses one rule.
- `RecordTryAsync` changes nothing when the stored `TryCount` is not the try number minus 1. So a dispatcher can repeat the call after a store failure, and a try is never recorded two times.
- Each try has `providerMessageId` and `providerResponse`, the text of the reply of the provider for a success, or null (D409). A store writes both in each try, also as null. `MsgHatchJson.DeserializeTries` reads a try with no `providerResponse` as null, so the tries of an earlier version read with no change, and the stored format keeps its version.
- A received message has no tries. `CompleteAsync` and `FailAsync` add 1 to its `TryCount` (D29).
- No record changes `ClaimCount` of a message: not `RecordTryAsync`, `CompleteAsync`, `FailAsync`, or a cancel (D515). Only the claim, the release, and the retry of a failed message write the count (sections 1.5 and 1.7).
- `CompleteAsync` and `FailAsync` change a received message only when its stored `LeaseUntilUtc` equals the `LeaseUntilUtc` of the message that the caller gives, in the same atomic operation (D373). Otherwise they change nothing, and give `FailureTypes.Conflict`, or `FailureTypes.NotFound` for a message that is not stored. So after a lost lease, a late result of the first processor never changes the message of the second claim. A store keeps the lease end exactly as its claim gives it back: the file store in the JSON of the file, SQLite as text, EF Core in the column `LeaseUntilUtc`, and MongoDB in `delivery.leaseUntilUtc.t`. A store of another storage compares the value that its claim returns.

## 1.5 The claim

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

## 1.6 Time, errors, and test data

- A store never reads the clock. The library gives each time to the store, for example `nowUtc` to `ClaimDueAsync` (section 4.14 of the design).
- A store returns a `Failure` for each expected failure, and does not throw (section 4.12 of the design). A busy or missing storage gives `FailureTypes.Unavailable`. A record that the code cannot read gives `FailureTypes.SerializationFailed`.
- The message of an error that a store makes from an exception is the name of the exception type, and then the code of the provider in parentheses, for example `SqlException (1205)`, `PostgresException (40001)`, `SqliteException (5)`, or `MongoCommandException (11600)` (D490). The file store writes its fixed sentence of the cause first, and then the name and the `HResult`, for example `A file operation of the file store failed. IOException (0x80070020)`. An exception with no code gives only the name. A `JsonException` of a stored value gives the name and its position in place of a code, for example `JsonReaderException (line 0, byte 14)`, with the numbers in the invariant culture, and a `JsonException` with no position gives only the name (D498). The message has the position only when the exception comes from a read of the stored bytes themselves, for example a syntax error of a file or of a JSON column. A read of a parsed part gives only the name, because its position counts from the start of the part: the event, the envelope, or the route trace of a message, the object of a state row file or a registry file after the read of its version, and the settings of a subscription (D529). So a content of a SQL store that is not JSON gives `JsonException` with no position, because the store puts it into its document as a JSON string. `MsgHatchJson` gives the same text for the JSON of a message, so `LastError` of a message that is not JSON holds no part of the stored value. The message never holds the text of the exception, because the text of a provider can hold the value of a key or a full file path, and the inbox stores the message of an error in `LastError`. `Failure.Exception` keeps the exception, so the log has the full text. An `InvalidDataException` of a stored format version keeps its message, because the library throws it with its own text. A message of the file stores names a file by its path inside the store: the path relative to the root folder of the store, with `/` between its parts on each operating system, for example `registry/tenants/north.json` (D499). It never holds the root folder or a folder above it, and a path that is not under the root folder gives only the file name. The one exception is the health check message of a missing root folder, which names the folder of `RootPath` for the log record of the events 1213 and 1317 (D499). A file with invalid JSON gives one form for each read: "The file store cannot read the JSON of the file {file}. Correct the file, or move it out of the folder of the store.", and then the type and the position of the JSON error (D498, D503). A store for another storage obeys the same rule.
- The SQLite, EF Core, and MongoDB stores keep the `MessageFlags` of each record as a signed 64-bit integer. A query finds a test message by its bit, for example `(Flags & 1) <> 0`, so a new member of `MessageFlags` needs no migration of a store (D375). The file store keeps the names of the flags in the JSON of a file, and the test messages in their own folder. `DeleteTestDataAsync` deletes each message with `MessageFlags.Test` of all tenants, with its tries, and keeps each other message (D82).

## 1.7 Delivery management

The delivery management of section 4.19 of the design uses these members of the tenant stores and the dispatch stores (D108):

- `QueryAsync` of a tenant store gives a page of summaries of the messages of its tenant, newest first: `CreatedAtUtc` descending, then `Id` descending (D112). An id compares as `Guid.CompareTo`, which is the order of its text in the format `D`. A summary has no content, so a SQL store reads only columns.
- `GetAsync` gives the whole message of its tenant, and for the outbox all its tries in the order of their numbers. An unknown id, or an id of another tenant, gives null.
- `RetryAsync` and `CancelAsync` change only the messages of its tenant, each in one atomic operation, and return the number of changed messages. The rules are in `DeliveryState.RetriedAt` and `DeliveryState.CancelledAt` (D110, D111). A retry sets `ClaimCount` of a failed message to its `TryCount`, so the message gets its 5 claims with no recorded try again, and keeps the count of a pending message (D515). The cancel of an outgoing message records the try of `PublishTry.Cancel` with the next try number, and keeps `LastError`.
- `CountAsync` of a tenant store counts only its tenant.

- `PurgeAsync` deletes up to `maxCount` finished messages of all tenants, with their tries (D128). A finished message has the status `Done`, `Failed`, or `Cancelled`, and its finish time is `LastTryAtUtc`, or `CreatedAtUtc` for a message with no try. Each library store deletes the oldest messages first, and the EF Core stores do this for each status, one status after the other (D521). A purge also deletes what records the key of a message, so a purged id is a new message when it comes again.
- `IChannelStateStore.CountAsync` counts the messages of all tenants that match a `TrafficQuery`: one `MessageCount` for each message type, channel, status, and test flag (D164). `CreatedFromUtc` is included, and `CreatedToUtc` is not. With `IncludeTest` false, it gives no row of the test messages. `OldestDueAtUtc` is set only in a row of the status `Pending`.
- A store that reads the messages into memory can use `InboxQuery.Matches`, `OutboxQuery.Matches`, `TrafficQuery.Matches`, `MessagePage.Of`, `DeliveryState.FinishedBefore`, and `MessageCount.Of`, so it follows the same rules as the library stores. `MsgHatchJson.DeserializeTries` reads the JSON array of the tries.
- A store builds each record that it returns, for example `DeliveryState`, `PublishTry`, `OutgoingMessageSummary`, `ReceivedMessageSummary`, `MessageCount`, `ChannelState`, and `TenantEntry`, with an object initializer (D548). Each member with no default is `required`, so a store sets each such member, also with the value null. A later version adds a member as an `init` property with a default, and breaks no store.

## 1.8 Versioning

Each persisted contract is backward compatible and has a version number (D24, section 4.13 of the design):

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

## 1.10 Channel states

The channel state role `IChannelStateStore` of the outbox dispatch store keeps the state of each channel as insert-only `ChannelState` rows (D106, D277, D551):

- A row is `Up`, or `Down` with the reason, `NextCheckAtUtc`, the error code, the error name, and the note. A channel with no row is up. The latest row is the current state.
- Each row has `Version`: 1 for the first row of the channel, and the version of the latest row plus 1. The store keeps a unique key on the channel and the version.
- Each row has `PreviousKind` and `PreviousDuration`: the kind of the previous row, and the time since its `SinceUtc` in whole milliseconds, 0 for a negative difference. Both are null for the version 1. So the up time of a period is the sum of `PreviousDurationMs` of the rows with `PreviousKind = 'Up'`, plus the open time of an up latest row.
- `SetChannelDownAsync` and `SetChannelUpAsync` read the latest row, and insert the row of `ChannelState.AfterDown` or `ChannelState.AfterUp`, or nothing when the state does not change. `SetChannelUpAsync` has the parameter `upAtUtc`, because a store reads no clock.
- A change is one insert, so no store needs a transaction. When another caller added the same version first, the insert adds nothing, and the store reads the latest row again. `ChannelState.Change` and `ChangeAsync` do these tries, at most three, and then give `FailureTypes.Conflict`.
- `TryStartChannelCheckAsync` updates only `NextCheckAtUtc` of the latest row. A store never changes another value of a row, and keeps all rows.
- `GetChannelStatesAsync(fromUtc)` gives the rows at or after `fromUtc` and the row of each channel that was current at `fromUtc`, newest first: by `SinceUtc`, then by the ordinal order of the channel names, then by the version. `ChannelState.NewestFirst` gives this order for a store that reads the rows into memory.

## 1.11 A storage for each tenant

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

## 1.13 Health check

The health role `IStoreHealthCheck` has `CheckHealthAsync`, with the shape of `ITransport.CheckHealthAsync` (D441, D551). Each dispatch store of the inbox and of the outbox implements it. The store checks of the health checks cast the registered dispatch store of their side to it, and call it (section 4.27 of the design):

- The check gives no error when the store can read its storage, and the error of `FailureType` when it cannot. It changes no message, and writes no row that a query or a claim reads.
- The check reads as little as it can. A store check calls it only when no claim of the loops of the store is newer than `TrafficWindow`, and keeps its result for `CacheDuration` (D434).
- The in-memory stores give no error.
- The file stores check that the root folder exists, and that the process can create, read, and delete a probe file with the extension `.probe` in the folder of the store. The store creates its folder, as it does at its first write. The file stores read only the message files, so a probe file that a crash leaves is no message.
- The SQLite stores run `SELECT 1 FROM MsgHatchInbox LIMIT 0` or `SELECT 1 FROM MsgHatchOutbox LIMIT 0`, so a missing table gives an error.
- The EF Core stores run a query of no row on their table, `Where(_ => false)`, on each provider. A missing table gives an error.
- The MongoDB stores send `ping` to the database, and read no document of their collection with a filter on the `_id` `MinKey`.
- With a storage for each tenant, `TenantInboxDispatchStore` and `TenantOutboxDispatchStore` check the store of each storage, and give the first error. The store check counts the storages and the failed storages, and the events 1505 and 1506 have the tenant ids (D438).
