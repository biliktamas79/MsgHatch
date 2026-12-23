Part of the [MsgHatch store guide](../stores.md).

# Registry stores

This file explains how each storage keeps the registry settings of the channels and the message types, and the tenants of the tenant registry.

## Registry settings

### 1.9 Rules for each store

A registry settings store keeps the stored settings of the channels and the message types on top of the code (D118, section 4.20 of the design):

- The settings belong to the whole system, not to a tenant (D114). So the store has no tenant field and no `For(TenantKey key)`.
- An entry is a `ChannelEntry` or a `MessageTypeEntry`. A save writes the entry only when the stored revision is `entry.Revision - 1`, and a missing entry has the revision 0. Else it gives `FailureTypes.Conflict` (D79). The library writer gives each entry its revision and its `LastModifiedAtUtc`.
- A delete of an unknown entry succeeds. After a delete, a new entry starts at the revision 1 again.
- `GetEntriesAsync` gives each list in the ordinal order of the names, so that each store gives the same result.
- `DisabledChannels` round-trips in its order. A channel entry and a message type entry with the same name are two entries.
- `StoredRegistry` reads all entries when the container creates it and after each `RegistryOptions.RefreshInterval`. A read error keeps its last snapshot. So a store gives `FailureTypes.SerializationFailed` for an entry that a person changed into an invalid value, and does not skip it.

### 2.7 JSON files

`FileSystemRegistrySettingsStore` keeps one file for each entry under `{RootPath}/registry` (section 4.20 of the design). `UseFileStores` registers it.

- The name of a file is the escaped name of the channel or the message type, and `.json` (D385). A name of 126 characters or more with only capital letters gives a file name of more than 255 characters, and `FailureTypes.ValidationFailed`.

- The file holds the entry as one JSON document with camelCase names, for example `{"schemaVersion":1,"channel":"Email","displayName":"Shop email","description":null,"enabled":false,"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}`. A message type file also has `disabledChannels` as an array of channel names.
- A new entry, with the revision 1, is a file that the store creates with `MessageFiles.TryCreate`, as a state row of a channel ([section 2.4](file-system.md#24-claim-pattern)). So of two writers only one creates it, and the other gets `FailureTypes.Conflict`.
- A change and a delete hold the lock file `registry/write.lock` open with no sharing. A change reads the stored revision, and writes the entry through a temporary file and a rename (D-5 of D385). So a crash leaves the old entry or the new entry whole. A change or a delete while another caller holds the lock gives `FailureTypes.Unavailable`. On Windows, a change while a reader holds the file of the entry also gives `FailureTypes.Unavailable`.
- A store of version 0.16.0 holds the file of the entry, and not the lock file. So when instances of 0.16.0 and 0.16.1 run on one folder, a change of the older instance can be lost with no `FailureTypes.Conflict`. Stop each instance of 0.16.0 before the first instance of 0.16.1 starts.
- A file with invalid JSON, the JSON null, or an invalid channel or message type name gives `FailureTypes.SerializationFailed` for the whole read.
- A file with no `schemaVersion` is version 1. A newer version gives `FailureTypes.UnsupportedVersion` for a read and for a change, so an older instance never writes its format over a newer file (D376).

### 3.7 SQLite

`SqliteRegistrySettingsStore` keeps the registry settings in the tables `MsgHatchChannelEntry` and `MsgHatchMessageTypeEntry` of the same database (section 4.20 of the design). `UseSqliteStores` registers it.

- A new entry, with the revision 1, is an `INSERT OR IGNORE`. A change is an `UPDATE ... WHERE Channel = @name AND Revision = @revision - 1`, or with `Type` for a message type. A changed row count of 0 gives `FailureTypes.Conflict`.
- `GetEntriesAsync` reads each table with `ORDER BY` the name. The names have only ASCII letters, digits, and `_`, so the binary order of SQLite is the ordinal order.
- A row with invalid JSON in `DisabledChannels`, an invalid name, or an invalid time gives `FailureTypes.SerializationFailed`.

### 4.7 EF Core

`EntityFrameworkRegistrySettingsStore` keeps the registry settings in `ChannelEntry` and `MessageTypeEntry` (section 4.20 of the design). `UseEntityFrameworkStores` registers it.

- A new entry, with the revision 1, is an EF Core insert. A failed insert of a stored name gives `FailureTypes.Conflict`.
- A change is one `ExecuteUpdateAsync` with the condition `Revision = @revision - 1`. A changed row count of 0 gives `FailureTypes.Conflict`.
- `GetEntriesAsync` sorts each list with the ordinal comparer, so each provider gives the same order.

### 5.7 MongoDB

`MongoDbRegistrySettingsStore` keeps the registry settings in `MsgHatchChannelEntry` and `MsgHatchMessageTypeEntry` (section 4.20 of the design). `UseMongoDbStores` registers it.

- A document is `{ _id: "Email", displayName, description, enabled, revision, lastModifiedAtUtc: { d, t } }`. A message type document also has `disabledChannels` as an array of channel names.
- A new entry, with the revision 1, is an `insertOne`, and a stored name gives `FailureTypes.Conflict`. A change is a `replaceOne` with the condition `revision: revision - 1`, and no matched document gives `FailureTypes.Conflict`.
- `GetEntriesAsync` sorts each list with the ordinal comparer. A field with another BSON type or an invalid name gives `FailureTypes.SerializationFailed`.

## Tenant registry

### 1.12 Rules for each store

A tenant registry store keeps the tenants of the whole system (D391, section 4.26 of the design):

- The tenants belong to the whole system, not to a tenant (D114). So the store has no tenant field and no `For(TenantKey key)`. With a storage for each tenant, the store uses the system storage.
- An entry is a `TenantEntry`. A save writes the entry only when the stored revision is `entry.Revision - 1`, and a missing entry has the revision 0. Else it gives `FailureTypes.Conflict` (D79). The library commands give each entry its revision and its `LastModifiedAtUtc`.
- A delete of an unknown tenant succeeds. After a delete, a new entry starts at the revision 1 again.
- `GetTenantsAsync` gives the entries in the ordinal order of the ids, so that each store gives the same turns of the dispatch composites. Two ids that differ only in case are two entries.
- `GetTenantAsync` reads one entry by its key in the storage, for example with a primary key or the `_id` of a document. `UseStoredTenants` calls it for each request of a management route, so it must not read the whole list.
- An id with an accented letter, or with characters that a file name escapes, round-trips.

### 2.7.1 JSON files

`FileSystemTenantRegistryStore` keeps one file for each tenant under `{RootPath}/registry/tenants` (section 1.12, D391). `UseFileStores` registers it.

- The name of a file is the escaped tenant id and `.json`, with `FileNames.Escape` (D359): for example `^north%2Ecom.json` for `North.com`. So two ids that differ only in case are two files. An escaped name of more than 255 characters gives `FailureTypes.ValidationFailed`.
- The file holds the entry as one JSON document with camelCase names, for example `{"schemaVersion":1,"tenant":"North.com","displayName":"North shops","description":null,"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}`.
- A new entry is a file that the store creates with `MessageFiles.TryCreate`, so of two writers only one creates it. A change and a delete hold the lock file `registry/tenants/write.lock`, and a change writes through a temporary file and a rename (D-5 of D385). A change or a delete while another caller holds the lock gives `FailureTypes.Unavailable`.
- `GetTenantAsync` reads only the file of the escaped id. `GetTenantsAsync` reads each file of the folder, and orders the entries by the ordinal order of the ids.
- A file with invalid JSON, the JSON null, or an invalid tenant id gives `FailureTypes.SerializationFailed`. A newer `schemaVersion` gives `FailureTypes.UnsupportedVersion` (D376).

### 3.7.1 SQLite

`SqliteTenantRegistryStore` keeps the tenants in the table `MsgHatchTenantEntry` of the same database (section 1.12, D391). `UseSqliteStores` registers it, and `UseSqliteTenantStores` registers it on the system file.

- The primary key is `Tenant` with the binary collation of SQLite, so two ids that differ only in case are two rows. `GetTenantAsync` reads one row by the key.
- A new entry, with the revision 1, is an `INSERT OR IGNORE`. A change is an `UPDATE ... WHERE Tenant = @tenant AND Revision = @revision - 1`. A changed row count of 0 gives `FailureTypes.Conflict`.
- `GetTenantsAsync` reads all rows and orders them by the ordinal order of the ids in .NET, because the binary order of UTF-8 in SQLite differs from the ordinal order of UTF-16 for a character outside the Basic Multilingual Plane.
- The schema creates the table with `CREATE TABLE IF NOT EXISTS`, and the table changes no version in `MsgHatchSchema`, because an older instance reads no tenant table. Checked fact of phase 66: an instance of version 0.16.1 opens a database file with the table, passes the version check, and writes a registry entry.

### 4.7.1 EF Core

`EntityFrameworkTenantRegistryStore` keeps the tenants in `TenantEntry`, `MsgHatchTenantEntry` on MySQL (section 1.12, D391). `UseEntityFrameworkStores` registers it.

- The entity `TenantEntryRow` has the key `Tenant` with at most 256 characters and the collation of the options, so with the binary collation of each dialect two ids that differ only in case are two rows. `GetTenantAsync` reads one row by the key.
- A new entry, with the revision 1, is an EF Core insert. A failed insert of a stored id gives `FailureTypes.Conflict`. A change is one `ExecuteUpdateAsync` with the condition `Revision = @revision - 1`, and a changed row count of 0 gives `FailureTypes.Conflict`.
- `GetTenantsAsync` sorts the rows with the ordinal comparer, so each provider gives the same order.
- The migration `Initial` of each provider package creates the table, and the SQLite migration of the unit tests has it too ([section 4.9](ef-core-providers.md#49-schema-migrations)).

### 5.7.1 MongoDB

`MongoDbTenantRegistryStore` keeps the tenants in `MsgHatchTenantEntry` (section 1.12, D391). `UseMongoDbStores` registers it.

- A document is `{ _id: "north", displayName, description, revision, lastModifiedAtUtc: { d, t } }`. The tenant id is `_id`, so `GetTenantAsync` is a `find` on `_id` with the index `_id_`, and two ids that differ only in case are two documents.
- A new entry, with the revision 1, is an `insertOne`, and a stored id gives `FailureTypes.Conflict`. A change is a `replaceOne` with the condition `revision: revision - 1`, and no matched document gives `FailureTypes.Conflict`.
- `GetTenantsAsync` sorts the entries with the ordinal comparer. A field with another BSON type or an invalid tenant id gives `FailureTypes.SerializationFailed`.
