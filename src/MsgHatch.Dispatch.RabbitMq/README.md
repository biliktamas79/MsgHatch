# MsgHatch.Dispatch.RabbitMq

The dispatch signal of [MsgHatch](https://github.com/biliktamas79/MsgHatch) between the hosts of one system on different machines. The package implements `IDispatchSignal` of `MsgHatch` with a fanout exchange of RabbitMQ, through `RabbitMQ.Client`, with any store.

Each process consumes one exclusive, auto-delete queue with a name from the broker, and skips its own messages. A lost connection makes the dispatch loops poll, and the signal connects again after 5 seconds. So the dispatch loops must poll. During an outage, a notify wakes the loops of its own process and returns no error, and the topic waits for the next connection, so the signal logs the outage one time.

## Install

```shell
dotnet add package MsgHatch.Dispatch.RabbitMq
```

## Quick start

Each process of the system selects the same shared stores, for example the SQLite stores, and calls the setup method with the same broker and the same exchange name:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseRabbitMqDispatchSignal();
```

`UseRabbitMqDispatchSignal` binds `RabbitMqSignalOptions` from the section `RabbitMqSignal` under the root of `AddMsgHatch`, by default `MsgHatch:RabbitMqSignal`, and validates them at the start of the host. The startup validation fails when `EnablePolling` of the inbox or the outbox is false. A value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseRabbitMqDispatchSignal(o => o.ExchangeName = "shop.dispatch");
```

With the scheme `amqps`, the connection uses TLS. The signal accepts the server certificate only when the machine trusts its chain, and the certificate has the host name of the URI. A certificate for another name fails the connect: the dispatch loops poll, and the signal logs a Warning and connects again after 5 seconds. The package has no option that turns this check off. With the scheme `amqp`, the connection has no TLS.

`DisposeAsync` of the signal starts no new connection, and publishes the notifications that wait for at most 2 seconds, so a loop of another host claims the released messages of the stop at once. The consumer reads its queue until then, because it shares the connection. `Dispose` stops at once.

## Options

[//]: # (options: RabbitMqSignalOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Uri` | `Uri` | none | Required. The AMQP URI of the broker, with the scheme `amqp` or `amqps`. |
| `ExchangeName` | `string` | `msghatch.dispatch` | Required. The fanout exchange of the signal. 1 to 255 characters from the ASCII letters, the digits, `_`, `-`, `.`, and `:`, and no start `amq.`. Two systems on one broker use two names. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "RabbitMqSignal": {
      "Uri": "amqp://127.0.0.1:5672",
      "ExchangeName": "msghatch.dispatch"
    }
  }
}
```

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Dispatch.NamedPipes](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Dispatch.NamedPipes)
