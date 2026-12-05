# MsgHatch.Inbound.MassTransit

The inbound MassTransit adapter of [MsgHatch](https://github.com/biliktamas79/MsgHatch). A host receives its domain events from a MassTransit bus, for example on RabbitMQ, and gives them to MsgHatch with no hand-written consumer for each message type. The adapter works for a `Publish` and for a `Send` to a named queue.

The package depends on `MassTransit` 8 (Apache-2.0), and on no transport package, so the host selects the transport. MassTransit 9 and later need a commercial license, and the support of version 8 ends on 2026-12-31.

## Install

```shell
dotnet add package MsgHatch.Inbound.MassTransit
```

## Setup

The host registers each message type with `AddMessage`, as for each other trigger, and selects the adapter:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseMassTransitInbound();
```

`UseMassTransitInbound` binds `MassTransitInboundOptions` from the section `MassTransitInbound` under the root of `AddMsgHatch`, by default `MsgHatch:MassTransitInbound`, and validates them at the start of the host. A value from code wins over the configuration.

In each receive endpoint of the host, `MsgHatchConsumer<TEvent>` takes the place of the hand-written consumer of the message type. The host keeps its queue names, its endpoint settings, its retry policy, and its transport. One endpoint can have several message types:

[//]: # (snippet: endpoints)
```csharp
bus.ReceiveEndpoint("orders", e =>
{
    e.MsgHatchConsumer<OrderPlaced>(context);
    e.MsgHatchConsumer<OrderShipped>(context);
});
```

A consumer of a message type makes MassTransit bind the exchange of the type to the queue of the endpoint, so the endpoint gets each `Publish` of the type and each `Send` to its queue. MassTransit makes a DI scope for each message, so `INotificationService` and the router get the scope of the message. When MassTransit makes the bus, `MsgHatchConsumer` throws `InvalidOperationException` when the host did not call `UseMassTransitInbound`, or when the event type has no `AddMessage` registration. A message type of MassTransit is a class with a namespace.

## Options

[//]: # (options: MassTransitInboundOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Mode` | `MassTransitInboundMode` | `Process` | `Process` or `Accept`, for all message types of the host. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "MassTransitInbound": {
      "Mode": "Process"
    }
  }
}
```

## Trimming and native AOT

The package sets no `IsAotCompatible`, because MassTransit 8 serializes with reflection and makes code at run time. Each public method of its setup classes has `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`, so a host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call.

## Version history

### 0.21.0 (2026-12-05)

- The first version: the inbound MassTransit adapter with `UseMassTransitInbound` and `MsgHatchConsumer<TEvent>` (D415 to D424).
