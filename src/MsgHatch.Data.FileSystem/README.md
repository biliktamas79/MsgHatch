# MsgHatch.Data.FileSystem

The JSON file stores of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package implements `IInboxStore`, `IOutboxStore`, `IRegistrySettingsStore`, and `ITenantRegistryStore` of `MsgHatch` as JSON files in one folder: the inbox under `{RootPath}/inbox`, the outbox under `{RootPath}/outbox`, the registry settings under `{RootPath}/registry`, and the tenants under `{RootPath}/registry/tenants`. With `UseStoredTenants` of `MsgHatch`, the tenants of the files are the tenant source.

Each id in a file or folder name is escaped, so two ids never give one name: each capital letter becomes `^` and the small letter, each `.` becomes `%2E`, and a character that a file name cannot have becomes its percent escape. A name that Windows reads as a device, `con`, `prn`, `aux`, `nul`, `com0` to `com9`, or `lpt0` to `lpt9`, gets its first letter as the percent escape of the scheme: for example `%63on` for `con`, `%6^eul` for `nul`, and `%6^cpt1` for `lpt1`. So a store on Windows keeps the data of such an id.

The stores depend on an atomic rename of a file. On Linux and macOS, they also need hard links in the folder. Some network file systems do not guarantee them, so use a database store there.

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

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Data.Sqlite](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.Sqlite)
- [MsgHatch.Subscriptions.Data.FileSystem](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Data.FileSystem)
