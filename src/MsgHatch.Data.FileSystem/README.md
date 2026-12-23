# MsgHatch.Data.FileSystem

The JSON file stores of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package implements `IInboxStore`, `IOutboxStore`, `IRegistrySettingsStore`, and `ITenantRegistryStore` of `MsgHatch` as JSON files in one folder: the inbox under `{RootPath}/inbox`, the outbox under `{RootPath}/outbox`, the registry settings under `{RootPath}/registry`, and the tenants under `{RootPath}/registry/tenants`. With `UseStoredTenants` of `MsgHatch`, the tenants of the files are the tenant source. The package also implements `IAttachmentStore` of `MsgHatch`, the store of the email attachment files, in a folder of its own.

Each id in a file or folder name is escaped, so two ids never give one name: each capital letter becomes `^` and the small letter, each `.` becomes `%2E`, and a character that a file name cannot have becomes its percent escape. A name that Windows reads as a device, `con`, `prn`, `aux`, `nul`, `com0` to `com9`, or `lpt0` to `lpt9`, gets its first letter as the percent escape of the scheme: for example `%63on` for `con`, `%6^eul` for `nul`, and `%6^cpt1` for `lpt1`. So a store on Windows keeps the data of such an id.

The stores depend on an atomic rename of a file. On Linux and macOS, they also need hard links in the folder. Some network file systems do not guarantee them, so use a database store there.

Create the root folder before the start of the host. A store never creates its root folder, because a missing root folder is often a volume that is not mounted. Each operation on a missing root folder gives `Unavailable`, and a retry succeeds after the mount. A store creates each folder below the root. Set the root to a folder inside the volume, not to the mount point itself, because on Linux a mount point is a folder that exists also with no volume.

## Install

```shell
dotnet add package MsgHatch.Data.FileSystem
```

## Quick start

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

## Health check

The inbox store and the outbox store implement `CheckHealthAsync` of the health role `IStoreHealthCheck` of their dispatch store. It checks that the root folder exists, and that the process can create, read, and delete a probe file with the extension `.probe` in the folder of the store. The check changes no message. `WithInboxStoreHealthCheck` and `WithOutboxStoreHealthCheck` of `MsgHatch` call it, and a successful claim of a dispatch loop within `TrafficWindow` saves the call.

## Attachment files

`UseFileAttachmentStore` selects the file attachment store. The outbox keeps only the key of each file, so a database outbox holds no binary data:

[//]: # (snippet: attachments-setup)
```csharp
services.AddMsgHatch()
    .UseFileStores("data/msghatch")
    .UseFileAttachmentStore("data/attachments");
```

- A file has the key `{yyyy-MM-dd}/{tenant folder}/{sha256}`: the UTC day of the received message, `no-tenant` or `tenants/{tenant name}` with the escape of the ids above, and the SHA-256 of the content in small hex letters. The same content of one day and tenant is one file.
- A save writes a temporary file, sends it to the disk, and gives it its name in one step, so a reader never sees half a file.
- A read accepts only the pattern of a key. A missing root folder gives `Unavailable`, as for the other stores of the package, and a missing file gives `NotFound`.
- The versions of a static file of the templates are the files `static/{store}/{company folder?}/{language}.{name}/{n}`: the store `shared` or `tenants/{tenant name}`, the company folder and the language with the escape of the ids above, and the version `n` from 1, for example `static/shared/en.terms.pdf/1`. A new version gets the time of the clock as its write time. The store keeps the SHA-256 of each version in memory, because a version never changes. Two processes that create one version at the same time get one file, and the second uses it. A name that is no version, for example `03`, stays as it is.
- `PurgeAsync` of the delivery commands deletes each day folder whose day ended at least 31 days ago, and at or before `finishedBeforeUtc`. An `Expiry` is at most 30 days, so no waiting email loses a file. It keeps each folder with another name. It deletes each static version whose next version has a write time at or before the same cutoff, and each temporary file `*.tmp` of the static folders that was written before it. The highest version of each file stays, also after a delete of the file in the template store, so delete such a folder by hand, and then restart each process that composes emails, because a process keeps the hash of each version.

The folder holds personal data: the files that the emails send. Give it the access rules of the outbox. Each process that composes emails and each process that sends them must use the same folder, for example a shared volume.

## A stop of the process

An add writes the message to a temporary file, and creates the id marker of the message with 2 lines: the path of the temporary file and the path of the message file. Then it renames the temporary file to the message file, and empties the marker. A stop of the process between the id marker and the rename leaves a marker with the paths of the add. The next add of the same id finishes that add: it renames the temporary file of the marker, or it adds the message again when the temporary file is gone. The sender of an event and the inbox add again after such a stop, so the store needs no scan at its start. A claim, a query, and a count read no file `*.tmp` or `*.stale` that a stop leaves.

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

[//]: # (options: FileAttachmentStoreOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `RootPath` | `string` | none | Required. The folder of the attachment files. Each process that composes or sends emails uses the same folder. |

[//]: # (snippet: attachment-options)
```json
{
  "MsgHatch": {
    "FileAttachments": {
      "RootPath": "data/attachments"
    }
  }
}
```

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Data.Sqlite](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.Sqlite)
- [MsgHatch.Subscriptions.Data.FileSystem](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Data.FileSystem)
