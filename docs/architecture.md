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

## The live traffic of the example

`ExampleApp` counts its traffic with two thin wrappers of the dispatch stores, as a logging wrapper does (D337). The messages flow through the wrappers with no change: a wrapper adds one count in memory after the inner store returns no error.

```mermaid
flowchart TD
    inboxLoop["Inbox loop"]
    outboxLoop["Outbox loop of each channel"]
    inboxWrapper["Inbox traffic wrapper<br/>after CompleteAsync, FailAsync"]
    outboxWrapper["Outbox traffic wrapper<br/>after RecordTryAsync"]
    inbox[("Inbox dispatch store")]
    outbox[("Outbox dispatch store")]
    counter["Traffic counter<br/>atomic adds in memory"]

    inboxLoop --> inboxWrapper --> inbox
    outboxLoop --> outboxWrapper --> outbox
    inboxWrapper -.-> counter
    outboxWrapper -.-> counter
```

The stats of the live traffic go to the UI with no inbox, no outbox, no channel, and no subscription (D338). A viewer joins a scope through the traffic hub, and `TrafficAccess` checks the roles and the claims of its token (D339).

```mermaid
flowchart TD
    subgraph exampleApp["ExampleApp"]
        counter["Traffic counter<br/>a bucket for each second"]
        publisher["Stats publisher<br/>closed seconds, kept history"]
        groups["TrafficHub groups<br/>a tenant group, a company group"]
        access["TrafficAccess<br/>roles and claims"]
    end
    subgraph adminUi["AdminUiExample"]
        page["Live traffic page<br/>bars of its own interval"]
    end
    browser["Browser<br/>test switch, stacked bars"]

    counter --> publisher --> groups --> page --> browser
    page -- "Watch" --> access --> groups
    publisher -. "backfill" .-> page
```

- Each count goes into the bucket of its own second. The publisher closes a second two seconds after its start, when no count of it can still arrive, so no count is lost. A count allocates nothing once its key has a counter in its second.
- The publisher keeps the closed seconds of each tenant for `TrafficStats:HistorySeconds`, 600 by default. It sends each closed second only to the groups of watched scopes: the whole tenant to the group of the tenant, and the outgoing rows of a company to the group of that company.
- `Watch` gives the kept seconds of the scope, so a page that opens or reconnects has its history at once.
- The page groups the seconds into bars of its own interval, aligned to the clock. A change of the interval needs no call to the server and leaves no gap.
- The seconds of a company have only the tries of the messages to the company and to its users. A received event has no company, so only the seconds of a tenant have the received rows.
- Each row has the flag `Test`. The switch of the page hides the test rows with no call to the server.
- The stats are no MsgHatch message. So they never reach the email client, they do not count themselves, and a closed second writes no log record.
