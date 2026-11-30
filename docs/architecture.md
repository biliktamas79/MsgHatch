# Architecture overview

This page draws the logical components of MsgHatch, the stages of a message, and the flow between them. The [design](design.md) holds the decisions behind each part. The [README](../README.md) lists the steps of the message flow in words.

## Domain events: the inbox and the outbox

```mermaid
flowchart TD
    sources["Event sources<br/>broker, HTTP API, host service"]
    accept["AcceptAsync"]
    process["ProcessAsync<br/>for a resilient broker"]
    inbox[("Inbox<br/>one row for each event")]
    inboxLoop["Inbox loop<br/>claim, process, complete"]
    subgraph pipeline["Pipeline"]
        router["Router<br/>subscriptions or a router of the host"]
        loader["Payload loader"]
        composer["Composer of each channel"]
    end
    outbox[("Outbox<br/>one row for each target and channel")]
    outboxLoop["Outbox loop of each channel<br/>claim, send, record the try"]
    transports["Transports<br/>email, SignalR, broker"]

    sources --> accept --> inbox --> inboxLoop --> router
    sources --> process --> router
    router --> loader --> composer --> outbox --> outboxLoop --> transports
```

- `AcceptAsync` writes the event into the inbox, and returns. The inbox loop then runs the pipeline for each claimed event (D12).
- `ProcessAsync` runs the pipeline at once, with no inbox row. A caller uses it when its source is a resilient broker that delivers the event again after an error (D12).
- The router gives one route for each target and channel. The router of `MsgHatch.Subscriptions` resolves the subscriptions of the default, the company, and the user level.
- The composer of each channel builds one outgoing message for each route. The outbox stores each message. The event consumer does not send (D101).
- Each channel has its own outbox loop. The loop claims the due messages, calls the transport, and records each try with its outcome. A failed try gets a retry, and an expired or suppressed message gets its outcome with no call of the transport.
- The dispatch signal wakes the loops after each write, so a host can turn the poll off (D102).
- The inbox and the outbox are durable. A message survives a restart, and each try stays on record until a purge.
