# MsgHatch.Data.FileSystem

The JSON file stores of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package implements `IInboxStore`, `IOutboxStore`, `IRegistrySettingsStore`, and `ITenantRegistryStore` of `MsgHatch.Domain` as JSON files in one folder: the inbox under `{RootPath}/inbox`, the outbox under `{RootPath}/outbox`, the registry settings under `{RootPath}/registry`, and the tenants under `{RootPath}/registry/tenants`. With `UseStoredTenants` of `MsgHatch.Domain`, the tenants of the files are the tenant source.

The stores depend on an atomic rename of a file. On Linux and macOS, they also need hard links in the folder. Some network file systems do not guarantee them, so use a database store there.

## Install

```shell
dotnet add package MsgHatch.Data.FileSystem
```

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseFileStores();
```

`UseFileStores` binds `FileStoreOptions` from the section `FileStores` under the root of `AddMsgHatch`, by default `MsgHatch:FileStores`, and validates them at the start of the host. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseFileStores("data/msghatch");
```

## Options

[//]: # (options: FileStoreOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `RootPath` | `string` | none | Required. The folder of the stores. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "FileStores": {
      "RootPath": "data/msghatch"
    }
  }
}
```

## Health check

The inbox store and the outbox store implement `CheckHealthAsync` of their dispatch store (D441). It checks that the root folder exists, and that the process can create, read, and delete a probe file with the extension `.probe` in the folder of the store. The check changes no message. `WithInboxStoreHealthCheck` and `WithOutboxStoreHealthCheck` of `MsgHatch.Domain` call it, and a successful claim of a dispatch loop within `TrafficWindow` saves the call (D434).

## Version history

### 0.24.0 (2026-12-05)

- The inbox store and the outbox store implement `ReleaseAsync`: they release a claimed message that the same claim still has (D457), with no change of the stored format or the schema. The file of a released message moves from `claimed` to `pending`.

### 0.22.0 (2026-12-05)

- The inbox store and the outbox store implement `CheckHealthAsync` with a read of the storage that changes no message (D441).

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.

### 0.18.0 (2026-12-04)

- Each publish try in the file of an outgoing message has `providerResponse`, the text of the reply of the provider for a success, or null (D409). A try of an earlier version with no `providerResponse` reads as null, so the files keep their format version.

### 0.17.0 (2026-12-04)

- `UseFileStores` registers `FileSystemTenantRegistryStore`, the tenant registry of D391: one file `{RootPath}/registry/tenants/{escaped id}.json` for each tenant, with `schemaVersion` 1, written through a temporary file and a rename. The name of a file is the id escaped with `FileNames.Escape` (D359), so two ids that differ only in case are two files.

### 0.16.1 (2026-12-03)

- Each changed file goes to a temporary file in its folder, to the disk with `Flush(flushToDisk: true)`, and then a rename gives it its name: also a state row of a channel and a registry entry (D-5, D-6). So a crash leaves the old file or the new file whole. The temporary file has a short name, so a tenant of the inbox can have an escaped name of 184 characters, and not only of 147.
- `TryStartChannelCheckAsync` takes the lock file `states/check.lock` of the channel, and a change or a delete of a registry entry takes the lock file `registry/write.lock` (D-5). An instance of 0.16.0 does not take these locks, so stop each instance of 0.16.0 on the folder before the first instance of 0.16.1 starts.
- A query, a count, and a purge skip a message file that a claim renames or that another process holds open, and give the other messages, not `Unavailable` for the whole call (D-9). A claim leaves a file that a query holds open in `claimed` until the lease ends, and claims the other files (D-10).
- A purge and the lease write of a claim run while no other change of the store instance runs, so a race no longer lists a message two times (D-11).
- One counter of the store instance gives the sequence of each file name. So messages with the same due time are claimed in the order of their add, also when an add of another due time comes between them (D-12, D144).
- A message with an unknown `DeliveryStatus` throws `ArgumentOutOfRangeException`, and the store writes no file. Before, the file went to `pending` (D-17).
- The file and folder names of an id come from one string, with no string for each character (H-16). The names do not change.

### 0.16.0 (2026-12-02)

- The inbox store completes or fails a received message only when its stored lease end equals the lease end of the claimed message, and else gives `Errors.Conflict` (D373). So a late result after a lost lease no longer changes the message of a second claim.
- Each state row file and registry file has `schemaVersion` 1 as its first property. A file with no version is version 1, and a newer version gives `Errors.UnsupportedVersion` for a read and for a change (D376).
- Breaking: `FileStoreOptionsValidator` is internal, because only the setup methods build it (D380). The setup validates the options at the start, as before.
- Breaking: the folder of a channel in the outbox and the file of a registry entry have the escaped name of the channel or the message type, for example `^email` for `Email`, so `Email` and `email` never share a folder on Windows or macOS. The layout has no new format version, because no version of the package was published (D353, D385).
- A file or folder name of more than 255 characters, for example of a long tenant id, gives `ValidationFailed` and not `Unavailable`, so a sender does not try again (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.
- The error of a file that the store cannot read names the path of the file. A file with invalid JSON also gets the fix: correct the file, or move it out of the folder of the store. An access failure states that the user of the process must have read and write access to the folder of the store.

### 0.15.0 (2026-12-02)

- Fix: a get, a complete, a fail, a retry, or a cancel of an inbox message with no tenant could find the file of a tenant whose name is the id of that message. The store now takes only a file whose name has exactly the key after the time and the sequence.

### 0.13.0 (2026-12-02)

- Fix: on Windows, a change of the state of a channel, a claim, or a read of the channel states could give `Errors.Unavailable` with a sharing violation. The call read the newest state file while the rename of a parallel change still held that file. The store now opens a state file with a share of delete, so the read succeeds.

### 0.12.0 (2026-12-01)

- Breaking: an id in a file or folder name has each `.` as `%2E` (D359). So the tenant `..` cannot name the parent folder, and Windows cannot remove the final dot of a tenant such as `acme.`. A stored file of an id with a dot keeps its old name, so move it before the update.
- A failed rename of a new message file also deletes the marker of the message, so the next add stores the message. Before, the next add reported success and stored nothing.

### 0.8.0 (2026-11-26)

- Breaking: the constant `FileStoreOptions.SectionName` is removed. `FileStoreOptions.SectionKey` is `FileStores`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:FileStores`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.1 (2026-11-23)

- Fix: on Linux and macOS, two parallel changes of the state of one channel could both report success, and the second state row replaced the first. So the pause of an operator could be lost. A new state row now gets its name with a hard link, which fails when the row exists.

### 0.1.0 (2026-11-22)

- The first version: the JSON file inbox, outbox, and registry settings stores in one folder with `UseFileStores`.
