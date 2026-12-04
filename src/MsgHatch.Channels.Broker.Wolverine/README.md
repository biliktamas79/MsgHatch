# MsgHatch.Channels.Broker.Wolverine

The Wolverine client of the [MsgHatch](https://github.com/biliktamas79/MsgHatch) broker channel. The package implements `IBrokerClient` of `MsgHatch.Channels.Broker` with the Wolverine of the host. The host selects the transport of Wolverine, for example RabbitMQ or Amazon SQS.

## Install

```shell
dotnet add package MsgHatch.Channels.Broker.Wolverine
```

## Setup

The host registers Wolverine with `Durability.UseSyncRetryBlock` true, and then selects the client:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseWolverineBroker();
```

The startup validation fails when the host did not register Wolverine, or when `Durability.UseSyncRetryBlock` is false. The package has no options of its own: the routes and the transport of each message are settings of Wolverine.

## Version history

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D401). WolverineFx 6 supports native AOT with the handler code that the host writes at build time and `TypeLoadMode.Static`, and its assemblies have the metadata `IsTrimmable` and `IsAotCompatible`. So the trim and AOT analyzers check the code of the package in each build, and each warning is an error. The API does not change.

### 0.16.0 (2026-12-02)

- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.6.0 (2026-11-25)

- Breaking: the package id is `MsgHatch.Channels.Broker.Wolverine`, not `MsgHatch.Broker.Wolverine`. Each namespace starts with `MsgHatch.Channels.Broker.Wolverine`, not `MsgHatch.Broker.Wolverine`. The class names and the setup methods do not change, so a host changes only its package reference and its `using` directives.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `WolverineFx` within the major 6 at the time of the pack, not on 6.61.0. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the Wolverine broker client with `UseWolverineBroker`.
