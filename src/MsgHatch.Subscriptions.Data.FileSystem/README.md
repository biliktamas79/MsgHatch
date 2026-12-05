# MsgHatch.Subscriptions.Data.FileSystem

The JSON file subscription store of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The package keeps the subscriptions as JSON files under `{RootPath}/subscriptions`, with one store instance for each tenant key. It shares the folder and the options of `MsgHatch.Data.FileSystem`.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Data.FileSystem
```

## Setup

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

## Version history

### 0.24.0 (2026-12-05)

- The package depends on `MsgHatch.Data.FileSystem` with the exact version 0.24.0 (D372), which releases the claimed messages that did not start at a stop of the host (D457). Update the two packages together.

### 0.22.0 (2026-12-05)

- The package depends on `MsgHatch.Data.FileSystem` with the exact version 0.22.0 (D372), which adds `CheckHealthAsync` to its inbox store and its outbox store (D441). Update the two packages together.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.
- The package depends on `MsgHatch.Data.FileSystem` with the exact version 0.19.0 (D372), which sets `IsAotCompatible` (D399). Update the two packages together.

### 0.18.0 (2026-12-04)

- The package depends on `MsgHatch.Data.FileSystem` with the exact version 0.18.0 (D372), which keeps the response of the provider with each publish try (D409). Update the two packages together.

### 0.16.1 (2026-12-03)

- The package depends on `MsgHatch.Data.FileSystem` with the exact version 0.16.1 (D372), which has fixes of phase 65. Update the two packages together.

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.FileSystem` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The store gives the subscriptions in pages in the ordinal order of the id text, and counts them for each message type and level (D377).
- Breaking: the folder of a message type has the escaped name of the message type, for example `^order^shipped` for `OrderShipped`, and `FindForDeliveryAsync` keeps only the subscriptions of the message type (D385).
- A company or user id whose folder name has more than 255 characters gives `ValidationFailed` and not `Unavailable` (D385).
- The store checks the rules 2.4.2 and 2.4.3 of the subscription domain under the lock of the owner folder, and gives `Errors.Conflict` (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.
- The error of a subscription file that the store cannot read names the path of the file. A file with invalid JSON also gets the fix: correct the file, or move it out of the folder of the store.

### 0.13.0 (2026-12-02)

- The store reads and writes the recipient kind `Addresses` of `MsgHatch.Subscriptions` 0.13.0 (D351). The kind stays text, and the address lists stay in the settings JSON, so the stored format does not change.

### 0.12.0 (2026-12-01)

- Breaking: an id in a folder name has each `.` as `%2E` (D359). So the tenant `..` cannot read the subscriptions of the other tenants, and the users `bob.` and `bob` never share a folder on Windows. Move the folder of an id with a dot before the update.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the JSON file subscription store with `UseFileSubscriptionStore`.
