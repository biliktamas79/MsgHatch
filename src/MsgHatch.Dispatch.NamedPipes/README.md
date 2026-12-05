# MsgHatch.Dispatch.NamedPipes

The dispatch signal of [MsgHatch](https://github.com/biliktamas79/MsgHatch) between the processes of one OS user on one machine. The package implements `IDispatchSignal` of `MsgHatch.Domain` with named pipes: a publisher process wakes the dispatch loops of the other processes at once, so a send does not wait for the next poll.

A lost signal only delays a send until the next poll, so the dispatch loops must poll.

## Install

```shell
dotnet add package MsgHatch.Dispatch.NamedPipes
```

## Setup

Each process of the system selects the same shared stores, for example the SQLite stores, and calls the setup method with the same pipe name prefix:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseNamedPipeDispatchSignal();
```

`UseNamedPipeDispatchSignal` binds `NamedPipeSignalOptions` from the section `NamedPipeSignal` under the root of `AddMsgHatch`, by default `MsgHatch:NamedPipeSignal`, and validates them at the start of the host. The startup validation fails when `EnablePolling` of the inbox or the outbox is false. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseNamedPipeDispatchSignal(o => o.PipeNamePrefix = "shop");
```

On Linux, the pipe of a topic is a socket in the folder of `XDG_RUNTIME_DIR`, for example `/run/user/1000/shop.inbox`. Only the user can write that folder, so another local user cannot take the name of a pipe first (D385). Each process of the system needs the same `XDG_RUNTIME_DIR`, or none. A process with another value does not reach the pipes, and the poll then delivers its messages.

With no `XDG_RUNTIME_DIR`, for example in a container, the socket is in the temp folder, for example `/tmp/CoreFxPipe_shop.inbox`. Each local user can write that folder, so a process of another user can take the name first, and the signal then stops until the name is free. The poll still delivers each message. In a container with one user, this is no risk. On macOS, each user has their own temp folder.

`DisposeAsync` of the signal stops its pipe servers at once, and writes the notifications that wait for at most 2 seconds, so a loop of another process claims the released messages of the stop at once (D467). `Dispose` stops both at once.

## Options

[//]: # (options: NamedPipeSignalOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `PipeNamePrefix` | `string` | none | Required. The start of the name of each pipe. 1 to 40 characters from the ASCII letters, the digits, `_`, and `-`. Two systems on one machine use two prefixes. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "NamedPipeSignal": {
      "PipeNamePrefix": "shop"
    }
  }
}
```

## Version history

### 0.24.1 (2026-12-05)

- The signal implements `IAsyncDisposable`: `DisposeAsync` stops the pipe servers at once, and each writer writes its waiting notification for at most 2 seconds (D467). Before, the dispose stopped the writers first, so the notification of the release at the stop could be lost. `Dispose` still stops both at once.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.

### 0.16.1 (2026-12-03)

- The write loop of a pipe owns its connection, and closes it when it ends (F-12). Before, a dispose closed the connection under a running write.

### 0.16.0 (2026-12-02)

- Breaking: `NamedPipeSignalOptionsValidator` is internal, because only `UseNamedPipeDispatchSignal` builds it (D380). The setup validates the options at the start, as before.
- Breaking: on Linux, the pipes are sockets in the folder of `XDG_RUNTIME_DIR`, and no longer in the temp folder (D385). A process of 0.16.0 and a process of an older version do not reach each other, so update all processes of a system together.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constant `NamedPipeSignalOptions.SectionName` is removed. `NamedPipeSignalOptions.SectionKey` is `NamedPipeSignal`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:NamedPipeSignal`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the named pipe dispatch signal between the processes of one machine with `UseNamedPipeDispatchSignal`.
