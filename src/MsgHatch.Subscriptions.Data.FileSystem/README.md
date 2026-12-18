# MsgHatch.Subscriptions.Data.FileSystem

The JSON file subscription store of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The package keeps the subscriptions as JSON files under `{RootPath}/subscriptions`, with one store instance for each tenant key. It shares the folder and the options of `MsgHatch.Data.FileSystem`, with its rule for the root folder: the store never creates the root folder, and each operation on a missing root folder gives `Unavailable`. It escapes each tenant, message type, company, and user id in a folder name as that package does. A name that Windows reads as a device, `con`, `prn`, `aux`, `nul`, `com0` to `com9`, or `lpt0` to `lpt9`, gets its first letter as the percent escape of the scheme: for example `%63on` for `con`, `%6^eul` for `nul`, and `%6^cpt1` for `lpt1`.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Data.FileSystem
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseFileStores()
    .UseSubscriptions()
    .UseFileSubscriptionStore();
```

`UseFileSubscriptionStore` shares `FileStoreOptions` with `UseFileStores`: the options bind from the section `FileStores` under the root of `AddMsgHatch`, by default `MsgHatch:FileStores`. A value from code here and in `UseFileStores` fails the startup validation, so set a value from code in one place only.

## Options

The options are `FileStoreOptions` of `MsgHatch.Data.FileSystem`:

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
- [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions)
- [MsgHatch.Data.FileSystem](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.FileSystem)
