# MsgHatch.Inbound.MassTransit

The inbound MassTransit adapter of [MsgHatch](https://github.com/biliktamas79/MsgHatch). A host receives its domain events from a MassTransit bus, for example on RabbitMQ, and gives them to MsgHatch with no hand-written consumer for each message type. The adapter works for a `Publish` and for a `Send` to a named queue.

The package depends on `MassTransit` 8 (Apache-2.0) with a range below `9.0.0`, and on no transport package, so the host selects the transport. MassTransit 9 and later need a commercial license, and the support of version 8 ends on 2026-12-31. After that date, the package stays on MassTransit 8, and MsgHatch gives no fix of MassTransit. A host that needs MassTransit 9 needs a commercial license and a later version of this package.

## Install

```shell
dotnet add package MsgHatch.Inbound.MassTransit
```

## Quick start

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

## Modes

The option `Mode` selects the call of the adapter for all message types of the host:

- `Process`, the default, calls `ProcessAsync`. The adapter routes each event in the consume, and stores its outgoing messages. The host needs the role `Consumer`.
- `Accept` calls `AcceptAsync`. The adapter adds each event to the inbox, and the inbox processor of a host with the role `Consumer` routes the event later. The host needs an inbox store with the lifetime `Singleton`. The inbox in the transaction of the host does not work, because the adapter never saves the context of the host.

The startup validation of the host fails when the host does not meet the need of its mode, and the text names the fix.

## Message context

The adapter makes the `MessageContext` of each event from the MassTransit message:

- The message id is the `MessageId` of MassTransit, which MassTransit sets for each `Publish` and `Send`. So a second delivery of one message stores nothing more. A message with no id, for example from a producer outside MassTransit, fails, and the adapter logs the event 3600.
- The tenant comes from the tenant function of the message type, when it has one. Else it comes from the header `msghatch-tenant`, else the event has no tenant.
- The header `msghatch-test` with the value `true`, in each letter case, makes a test message. The value `false` and no header make a real message.
- A header value that is not valid fails, and the adapter logs the event 3601 with the name of the header, never its value. So a test message never goes out as a real message.

The broker channel of MsgHatch writes the same headers, so an event of another MsgHatch host keeps its tenant and its test flag. The adapter trusts each producer on the bus. `WithMassTransitTenant` sets the tenant function of a message type, and a second call replaces it:

[//]: # (snippet: tenant)
```csharp
services.AddMsgHatch()
    .AddMessage("OrderPlaced", 1, InboundJsonContext.Default.OrderPlaced, m => m
        .WithMassTransitTenant(static e => e.Tenant is null ? null : TenantId.Create(e.Tenant).Value))
    .UseMassTransitInbound();
```

## Outcome of a consume

- A result of `ProcessAsync` completes the message, also with failed or skipped routes. An inbox id of `AcceptAsync` also completes the message. The pipeline logs each failed route, and a second try gives the same route error.
- An error makes the adapter throw `InvalidOperationException`, because MassTransit knows a failure only as an exception. The text names the event type, the message id, and the name and the code of the error type, never the message of the error. `InnerException` is the exception of the error when it has one, and `Data["MsgHatch.Transient"]` holds whether the error type is transient. A transient error of one route is such an error. The pipeline stores the messages of the other routes first, so a retry adds only the route that failed before.
- MassTransit then applies the retry policy of the endpoint, moves the message to the queue `{queue}_error` after the last try, and publishes `Fault<TEvent>`. With no retry policy, the first error moves the message. A permanent error moves the message too, so the error queue keeps the event for a fix and a move back.
- A cancel of the consume gives `OperationCanceledException` with the token of the consume, so a stop of the bus is not a failure of the message. MassTransit cancels that token only when the stop token of the bus is cancelled, for example at the end of the shutdown timeout of the host. Until then, the stop waits for the consume. MassTransit does not move the message to the error queue. On RabbitMQ, the message stays unacknowledged until MassTransit closes its connection at the end of the process, and the broker then puts the message back into the queue.

A retry filter retries only a transient error, and moves a message with a permanent error at once:

[//]: # (snippet: retry)
```csharp
e.UseMessageRetry(r =>
{
    r.Immediate(2);
    r.Ignore<InvalidOperationException>(static x => x.Data["MsgHatch.Transient"] is false);
});
e.MsgHatchConsumer<OrderPlaced>(context);
```

## Trace

The adapter has no span of its own. When the host listens to the source `MassTransit`, the `process` span of MsgHatch is a child of the consume span of MassTransit, in the trace of the producer. With no listener on `MassTransit`, MassTransit makes no span, and the `process` span starts a new trace. So a host that wants the `process` span in the trace of the producer adds `AddSource("MassTransit")` and `AddSource("MsgHatch")` to its tracer setup. Each send starts a new trace, with a link to the `process` span. With the mode `Accept`, the inbox processor links its `process` span to the span of MassTransit. With `Accept` and the parent mode of `InboxTrace` of `MsgHatch`, the `process` span of the first try is a child of that span.

## Move from a hand-written consumer

A host with a hand-written consumer for each message type moves to the adapter in three steps:

1. Register each message type with `AddMessage`, and call `UseMassTransitInbound`.
2. In each receive endpoint, put `e.MsgHatchConsumer<TEvent>(context)` in place of the consumer of the message type. Keep the queue name, the endpoint settings, and the retry policy.
3. Remove the consumer classes and their registrations.

The message types stay in their packages, with no MsgHatch type. The producers do not change. A consumer that ignored the result of its call lost each failed event. The adapter gives each error to MassTransit, so the retry policy and the error queue of the endpoint get the failed events.

## Trimming and native AOT

The package sets no `IsAotCompatible`, because MassTransit 8 serializes with reflection and makes code at run time. Each public method of its setup classes has `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`, so a host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call.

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

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch)
- [MsgHatch.Channels.Broker](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Broker)
