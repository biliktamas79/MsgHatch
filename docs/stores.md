# MsgHatch stores

This guide explains how the library stores keep the inbox, the outbox, the subscriptions, the registry settings, and the attachment files of the emails, and what a store for another storage must do. It covers the JSON file stores, the SQLite stores, the EF Core stores, and the MongoDB stores.

The design is the source of each rule. [Section 4.5](design/4.05-persistence.md) has the persistence rules, [section 4.6](design/4.06-contracts.md) has the contract rules, and [section 4.13](design/4.13-contract-versioning.md) has the versioning rules. This guide puts these rules together for each storage kind, and names the decision of each rule, for example D26.

## Files of this guide

The files are in `docs/stores/`. Read the rules for each store first, and then the file of your storage. Each section number is unique in the whole guide, so a number names the same section in each reference.

| File | Content | Sections |
|---|---|---|
| [Rules for each store](stores/rules.md) | The two parts and the roles of a store, the tenant field, the message format, the publish tries, the claim, the errors, the versioning, the channel states, a storage for each tenant, and the health check | 1.1 to 1.8, 1.10, 1.11, and 1.13 |
| [JSON file stores](stores/file-system.md) | The inbox and the outbox as JSON files in folders | 2.1 to 2.5, and 2.8 |
| [SQLite stores](stores/sqlite.md) | The inbox and the outbox in SQLite, and a file for each tenant | 3.1 to 3.5, 3.8, and 3.9 |
| [EF Core stores](stores/ef-core.md) | The inbox and the outbox in EF Core, the inbox in the transaction of the host, and the dispatch signal on PostgreSQL | 4.1 to 4.5, and 4.10 to 4.12 |
| [EF Core dialects and schema migrations](stores/ef-core-providers.md) | The dialect contract of a provider package, and the migrations of the schema | 4.8 and 4.9 |
| [MongoDB stores](stores/mongodb.md) | The inbox and the outbox in MongoDB, and the dispatch signal | 5.1 to 5.5, 5.8, and 5.9 |
| [Subscription stores](stores/subscriptions.md) | The subscriptions on each storage | 2.6, 3.6, 4.6, and 5.6 |
| [Registry stores](stores/registries.md) | The registry settings and the tenant registry: the rules, and each storage | 1.9, 2.7, 3.7, 4.7, 5.7, 1.12, 2.7.1, 3.7.1, 4.7.1, and 5.7.1 |
| [Attachment files](stores/attachments.md) | The files of the email attachments, and the static versions | 7.1 to 7.6 |

## 6. A store for another storage

A consumer can write a store for another storage. Do these steps:

1. Implement each role of the dispatch store of each side ([section 1.1](stores/rules.md#11-two-parts-on-one-storage)) and its method `For(TenantKey key)`, or two classes on one storage.
2. Keep the tenant, the flags, the versions, and the tries of each message in fields that a query can read.
3. Write and read each message with `MsgHatchJson`, and each subscription setting with `ChannelSettingsJson`.
4. Make `ClaimDueAsync`, `RecordTryAsync`, `ReleaseAsync`, `RetryAsync`, and `CancelAsync` atomic in your storage. Add 1 to `ClaimCount` in the operation of the claim, subtract 1 in the operation of the release, and write the count of `DeliveryState.RetriedAt` in the retry ([section 1.5](stores/rules.md#15-the-claim), D515). A store that keeps the count 0 gives its messages no claim limit (D514). Keep the channel states as insert-only rows with a unique key on the channel and the version, and add each row with `ChannelState.Change` or `ChangeAsync` ([section 1.10](stores/rules.md#110-channel-states)).
5. Register the store with `UseInboxStore`, `UseOutboxStore`, `UseInboxDispatchStore`, and `UseOutboxDispatchStore`, with `UseSubscriptionStore`, or with `UseRegistrySettingsStore`. The first resolve of a dispatch store with a missing role throws `InvalidOperationException` (D551).
6. Add one subclass of each contract base class, which gives each role of the store to the base, for example `OutboxStoreTestsBase<TStore>` with `StoreRoles.OfOutbox(store)`, `SubscriptionStoreTestsBase<TStore>`, `RegistrySettingsStoreTestsBase<TStore>`, and `TenantRegistryStoreTestsBase<TStore>` (section 5.5 of the design).
7. Keep a schema version in your storage, and a golden-file sample for each released version of your own types.
8. Implement `CheckHealthAsync` of `IStoreHealthCheck` on the two dispatch stores, with a read of the storage that changes no message ([section 1.13](stores/rules.md#113-health-check)).
9. For one storage for each tenant, call `UseStorageForEachTenant` with the four parts of the storage of each key, in place of the four methods of step 5 ([section 1.11](stores/rules.md#111-a-storage-for-each-tenant)).

The in-memory stores of `MsgHatch` follow each rule and pass each contract base class, so they are the reference implementation (D119).
