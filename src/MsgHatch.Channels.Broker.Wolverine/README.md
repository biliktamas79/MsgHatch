# MsgHatch.Channels.Broker.Wolverine

The Wolverine client of the [MsgHatch](https://github.com/biliktamas79/MsgHatch) broker channel. The package implements `IBrokerClient` of `MsgHatch.Channels.Broker` with the Wolverine of the host. The host selects the transport of Wolverine, for example RabbitMQ or Amazon SQS.

## Install

```shell
dotnet add package MsgHatch.Channels.Broker.Wolverine
```

## Quick start

The host registers Wolverine with `Durability.UseSyncRetryBlock` true, and then selects the client:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseWolverineBroker();
```

The startup validation fails when the host did not register Wolverine, or when `Durability.UseSyncRetryBlock` is false. The package has no options of its own: the routes and the transport of each message are settings of Wolverine.

The client sends each message through a new `MessageBus` on the runtime of Wolverine. A host that registers a `Func<IMessageBus>` with the key `WolverineBrokerExtensions.MessageBusKey` changes this: the client then uses the bus that the function gives for each publish. A `Func<IMessageBus>` with no key has no effect.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Channels.Broker](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Broker)
- [MsgHatch.Channels.Broker.AmazonSns](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Broker.AmazonSns)
