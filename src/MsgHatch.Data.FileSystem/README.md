# MsgHatch.Data.FileSystem

The JSON file stores of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package implements `IInboxStore`, `IOutboxStore`, and `IRegistrySettingsStore` of `MsgHatch.Domain` as JSON files in one folder: the inbox under `{RootPath}/inbox`, the outbox under `{RootPath}/outbox`, and the registry settings under `{RootPath}/registry`.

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

## Version history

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
