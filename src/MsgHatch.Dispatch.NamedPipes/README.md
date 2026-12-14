# MsgHatch.Dispatch.NamedPipes

The dispatch signal of [MsgHatch](https://github.com/biliktamas79/MsgHatch) between the processes of one OS user on one machine. The package implements `IDispatchSignal` of `MsgHatch` with named pipes: a publisher process wakes the dispatch loops of the other processes at once, so a send does not wait for the next poll.

A lost signal only delays a send until the next poll, so the dispatch loops must poll.

## Install

```shell
dotnet add package MsgHatch.Dispatch.NamedPipes
```

## Quick start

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

On Linux, the pipe of a topic is a socket in the folder of `XDG_RUNTIME_DIR`, for example `/run/user/1000/shop.inbox`. Only the user can write that folder, so another local user cannot take the name of a pipe first. Each process of the system needs the same `XDG_RUNTIME_DIR`, or none. A process with another value does not reach the pipes, and the poll then delivers its messages.

With no `XDG_RUNTIME_DIR`, for example in a container, the socket is in the temp folder, for example `/tmp/CoreFxPipe_shop.inbox`. Each local user can write that folder, so a process of another user can take the name first, and the signal then stops until the name is free. The poll still delivers each message. In a container with one user, this is no risk. On macOS, each user has their own temp folder.

`DisposeAsync` of the signal stops its pipe servers at once, and writes the notifications that wait for at most 2 seconds, so a loop of another process claims the released messages of the stop at once. `Dispose` stops both at once.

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

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Dispatch.RabbitMq](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Dispatch.RabbitMq)
