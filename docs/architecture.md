# Architecture overview

This page draws the logical components of MsgHatch, the stages of a message, and the flow between them. The [design](design.md) holds the decisions behind each part. The [README](../README.md) lists the steps of the message flow in words.

## Domain events: the inbox and the outbox

```mermaid
flowchart TD
    sources["Event sources<br/>broker, HTTP API, host service"]
    accept["AcceptAsync"]
    process["ProcessAsync<br/>for a resilient broker"]
    acceptCheck["Tenant check<br/>with an ITenantSource of the host"]
    processCheck["Tenant check<br/>with an ITenantSource of the host"]
    notFound["Errors.NotFound<br/>no keyed service of the tenant"]
    massTransit["MassTransit bus<br/>MsgHatchConsumer of the inbound adapter"]
    inbox[("Inbox<br/>one row for each event")]
    inboxLoop["Inbox loop<br/>claim, process, complete"]
    subgraph pipeline["Pipeline"]
        router["Router<br/>subscriptions or a router of the host"]
        loader["Payload loader"]
        composer["Composer of each channel"]
    end
    outbox[("Outbox<br/>one row for each target and channel")]
    attachments[("Attachment store<br/>the files of the emails, by day")]
    outboxLoop["Outbox loop of each channel<br/>claim, send, record the try"]
    transports["Transports<br/>email, SignalR, broker"]
    purge["PurgeAsync of the delivery commands<br/>a timer of the host"]

    sources --> accept --> acceptCheck --> inbox --> inboxLoop --> router
    sources --> process --> processCheck --> router
    acceptCheck -->|"unknown tenant and Refuse"| notFound
    processCheck -->|"unknown tenant and Refuse"| notFound
    massTransit -->|"mode Accept"| accept
    massTransit -->|"mode Process"| process
    router --> loader --> composer --> outbox --> outboxLoop --> transports
    outbox -->|"transient error of a route, after the store"| inboxLoop
    composer -->|"save the files of an email, before the add"| attachments
    attachments -->|"open the files at the send"| transports
    purge -.->|"finished messages"| inbox
    purge -.->|"finished messages"| outbox
    purge -.->|"day folders after the longest expiry"| attachments
```

- `AcceptAsync` writes the event into the inbox, and returns. The inbox loop then runs the pipeline for each claimed event (D12).
- `ProcessAsync` runs the pipeline at once, with no inbox row. A caller uses it when its source is a resilient broker that delivers the event again after an error (D12).
- In a host with an `ITenantSource`, `AcceptAsync` and `ProcessAsync` ask the source for the tenant of each event with a tenant, before the first keyed resolve. With the default `Refuse` of `InboxOptions.UnknownTenant`, an unknown tenant gives `FailureTypes.NotFound`, and with `Store`, the event goes on with the Warning event 1014 (D479, D480, D492). A claimed inbox message gets no check, because it is already in the store.
- The inbound adapter `MsgHatch.Inbound.MassTransit` gives each event of a MassTransit bus to `ProcessAsync` or to `AcceptAsync` by its mode, with no consumer of the host for each message type (D415, D418).
- The router gives one route for each target and channel. The router of `MsgHatch.Subscriptions` resolves the subscriptions of the default, the company, and the user level.
- The composer of each channel builds one outgoing message for each route. The outbox stores each message. The event consumer does not send (D101).
- A transient error of one route, or an outer error of the composer of one of two or more channels, fails the event after the pipeline stored the messages of the other routes. The inbox loop, or the broker of `ProcessAsync`, gives the event again. The outbox keeps each stored message, so only a route that failed before gives a new message (D505, D513).
- Each channel has its own outbox loop. The loop claims the due messages, calls the transport, and records each try with its outcome. A failed try gets a retry, and an expired or suppressed message gets its outcome with no call of the transport.
- Each claim adds 1 to the claim count of a message, and a release of a claimed message that did not start subtracts 1. A message with more than 5 claims with no recorded try gets no send and no pipeline run: the outbox loop records a final try with `TooManyClaims`, and the inbox loop fails the message (D514). So a message that stops the process, or that cannot record its try, ends after 5 such claims.
- When the record of a send that succeeded fails 2 times, the outbox loop keeps the try in the memory of the process. The next claim of that message in the same process records the kept try, and calls no transport (D517).
- The dispatch signal wakes the loops after each write, so a host can turn the poll off (D102).
- The inbox and the outbox are durable. A message survives a restart, and each try stays on record until a purge.
- The email composer saves the files of an email in the attachment store before the pipeline adds the outgoing messages, and the email keeps only the key of each file (D604, D606). The email transport opens each file at the send, checks its length, and disposes it after the send (D611). So the process that composes and the process that sends need the same root of the files.
- `PurgeAsync` of the delivery commands deletes the finished messages, and then each day folder of the attachment store whose day ends at or before the cutoff of D608: the earlier of the cutoff of the messages and the time minus the longest expiry of an email registration with attachments and 1 day. So a purge never deletes a file of an email that can still go out.

## Health checks

A run of a store check or a channel check of `HealthCheckService` reads the state of this process first, and calls a store only when that state is too old (D434):

```mermaid
flowchart TB
    run(["A run of a store check or a channel check"]) --> claim{"A claim of a loop of this process<br/>newer than TrafficWindow?"}
    claim -- "yes, with no error" --> fromClaim["Result from the claim, with no store call<br/>store check: Healthy<br/>channel check: the down state of the claim"]
    claim -- "no, or the claim failed" --> kept{"A kept result newer<br/>than CacheDuration?"}
    kept -- yes --> keptResult["The kept result"]
    kept -- no --> kind{"Kind of check"}
    kind -- "store check" --> health["Wait for one shared refresh:<br/>CheckHealthAsync"]
    kind -- "channel check" --> first{"A kept state exists?"}
    first -- yes --> stale["Start one refresh of GetDownChannelsAsync<br/>and give the kept state with no wait"]
    first -- no --> wait["Wait for the first refresh<br/>of GetDownChannelsAsync"]
    wait -- "store error" --> unknown["Degraded, state Unknown"]
    health --> answers{"The store answers?"}
    answers -- "no, in the system storage,<br/>or not within 30 seconds" --> failure["FailureStatus"]
    answers -- "no, only in tenant storages" --> tenants["Degraded, and the log has the tenant ids"]
    answers -- yes --> failedClaim{"The last claim failed?"}
    failedClaim -- yes --> claimError["Degraded with claimError"]
    failedClaim -- no --> healthy["Healthy"]
```

- A refresh waits for its store call at most 30 seconds, and then ends with the store error `Unavailable` (D574). The call keeps running with no cancel, no refresh calls the store again while it runs, and its result becomes the kept result at its end.
- The dispatch check reads only the state of the loops in memory: whether each loop runs (D436).
- The backlog check counts the pending messages of the outbox with the cache of a channel check: only its first run waits for a count.
- The provider check (D437). A channel stays up in the stored state until a send fails, so a run of a channel check also checks the provider of an idle channel. When the last answer of the transport of the channel in this process is older than `ProviderCheckAfter`, the run starts one call of `ITransport.CheckHealthAsync` in the background, and gives its result with no wait. The call marks the channel down or up, as `CheckChannelAsync` does, and the next run shows the new state.
- A result holds no tenant id and no text of an exception (D433). A store that fails only in tenant storages gives `Degraded`, and the log has the tenant ids (D438).

## The live traffic

`UseTrafficMonitoring` counts the traffic of a process with two thin wrappers of the dispatch stores, as a logging wrapper does (D343). The messages flow through the wrappers with no change: a wrapper adds one count in memory after the inner store returns no error.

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

The closed seconds go to a page with no inbox, no outbox, no channel, and no subscription (D344). A watch streams them from the monitor through the traffic hub, and the rules of the host check the caller (D346). In the example, `TrafficAccess` checks the roles and the claims of the token (D339, D349).

```mermaid
flowchart TD
    subgraph host["Host with the stores, for example ExampleApp"]
        counter["Traffic counter<br/>a bucket for each second"]
        monitor["Traffic monitor<br/>closed seconds, kept history"]
        resolver["Scope resolver<br/>the companies of the targets of a tenant"]
        hub["Traffic hub<br/>a stream for each watch"]
        rules["CanWatch<br/>the rules of the host"]
    end
    subgraph adminUi["Admin host, for example AdminUiExample"]
        client["Traffic client<br/>a connection for each watch"]
        page["Live traffic page<br/>bars of its own interval"]
    end
    browser["Browser<br/>test switch, stacked bars"]

    counter --> monitor --> hub --> client --> page --> browser
    monitor -.-> resolver
    hub -- "Watch" --> rules
```

- Each count goes into the bucket of its own second. The monitor closes a second two seconds after its start, when no count of it can still arrive, so no count is lost. A count allocates nothing once its key has a counter in its second.
- The monitor keeps the closed seconds of each tenant for `MsgHatch:Traffic:HistorySeconds`, 600 by default. A watch gets the kept seconds of its scope first, so a page that opens or reconnects has its history at once, and then each closed second.
- The hub streams each watch, so it keeps no state of a watcher. The client connects again after the end of its connection, and skips each second that it gave before.
- The page groups the seconds into bars of its own interval, aligned to the clock. A change of the interval needs no call to the server and leaves no gap.
- The monitor asks the scope resolver one time for each tenant of a closed second, and keeps one row for each company, message type, channel, outcome, and test flag (D555). A resolver that throws counts the tries of its call with no company, so the second still goes into the history (D573).
- The seconds of a company have only the tries of the messages to the company and to its users. A received event has no company, so only the seconds of a tenant have the received rows.
- Each row has the flag `Test`. The switch of the page hides the test rows with no call to the server.
- The closed seconds are no MsgHatch message. So they never reach a channel, they do not count themselves, and a closed second writes no log record, apart from the Warnings 3406 and 3407 of the scope resolver.
- The monitor counts only its own process (D350).
