# MsgHatch

The core of [MsgHatch](https://github.com/biliktamas79/MsgHatch), a .NET library for message routing, message templates, and delivery through an inbox and an outbox. The package has:
- The DI builder `AddMsgHatch` and the registration of the message types.
- The router contract `IMessageRouter<TEvent>`, the payload loader contract, and the composer contract of the channels.
- The inbox processor and the outbox dispatcher: dispatch loops with leases, retries, expiry, and the down state of a channel.
- The store contracts, the in-memory stores, the registries of the channels and the message types, and the dispatch signal in one process.
- The delivery management API, the registry API, and the tenant API (`IDeliveryQueries`, `IDeliveryCommands`, `IRegistryQueries`, `IRegistryCommands`, `ITenantQueries`, and `ITenantCommands`).
- The traces and the metrics of `MsgHatchTelemetry`.
- The traffic monitoring: the counts of the dispatch stores, the closed seconds of each tenant, and `ITrafficQueries`.

A host adds a channel package (for example `MsgHatch.Channels.Email`), a store package (for example `MsgHatch.Data.Sqlite`), and a router (for example `MsgHatch.Subscriptions`).

MsgHatch needs the ICU culture data of .NET, because it checks each language against the predefined cultures. A host with `InvariantGlobalization` has no predefined culture, so the check of `DefaultLanguage` fails at the start. Set `InvariantGlobalization` to false in the project of the host.

## Install

```shell
dotnet add package MsgHatch
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch(o => o.DefaultLanguage = "hu")
    .UseInMemoryStores();
```

`AddMsgHatch` binds `MsgHatchOptions` from the root of the configuration sections of MsgHatch, by default the section `MsgHatch`, and validates all options at the start of the host. A value from code wins over the configuration, also when the host calls `AddMsgHatch` more than one time. The in-memory stores are not durable: a restart loses each message in the inbox or the outbox, so use them only for tests and demos.

A first delivered message needs a message type with a router and a channel, and a worker that runs the dispatch loops. This setup registers the domain event `OrderPlaced` of the host as a message type, and adds the worker:

[//]: # (snippet: first-message)
```csharp
services.AddMsgHatch()
    .UseInMemoryStores()
    .AddMessage("OrderPlaced", 1, AppJsonContext.Default.OrderPlaced, static m => m
        .WithRouter<OrderPlacedRouter>()
        .AsChannel<OrderNotice, OrderNoticeComposer>(new ChannelId("Notices"), "OrderNotice", 1, AppJsonContext.Default.OrderNotice));
services.AddHostedService<MsgHatchWorker>();
```

- `OrderPlacedRouter` is the `IMessageRouter<OrderPlaced>` of the message type. It gives one route: the user of the order on the channel `Notices`.
- `OrderNoticeComposer` is the `IEnvelopeComposer<OrderPlaced, OrderNotice>` of the channel. It composes one `OrderNotice` for each route.
- `AppJsonContext` is the source-generated JSON context of the host, with the types `OrderPlaced` and `OrderNotice`.
- The host registers the channel `Notices` with `AddChannelType`, and the `ITransport` of the channel with `UseTransport`. A channel package does these steps in its setup method, and gives a short form of `AsChannel`, for example `AsEmail(name)` of `MsgHatch.Channels.Email`.

The core registers no hosted service. The worker of the host runs the inbox loop and the outbox loops until the stop of the host:

[//]: # (snippet: worker)
```csharp
public sealed class MsgHatchWorker(IInboxProcessor inbox, IOutboxDispatcher outbox) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken) =>
        await Task.WhenAll(inbox.RunAsync(stoppingToken).AsTask(), outbox.RunAsync(stoppingToken).AsTask());
}
```

Then `AcceptAsync` of `INotificationService` stores an event in the inbox, as the section Send an event shows. The inbox loop routes the event, and stores one outgoing message for each route in the outbox. The outbox loop of the channel then sends each message through the transport. A host with only one role starts only the loop of its role, as the [worker of the example app](https://github.com/biliktamas79/MsgHatch/blob/main/examples/ExampleApp/MsgHatchWorker.cs) does.

A host that keeps the settings of its parts under its own sections gives another root with `configSectionPath`. Each section of MsgHatch is then under this root, also the sections of the other MsgHatch packages, for example `App:Messaging:Retry:Inbox` and `App:Messaging:Resend`:

[//]: # (snippet: root)
```csharp
services.AddMsgHatch(configSectionPath: "App:Messaging")
    .UseInMemoryStores();
```

[//]: # (snippet: root)
```json
{
  "App": {
    "Messaging": {
      "DefaultLanguage": "de",
      "Retry": {
        "Inbox": {
          "MaxTryCount": 10
        }
      }
    }
  }
}
```

The first call of `AddMsgHatch` sets the root. A later call with no root keeps it, and a later call with another root fails the startup validation. To move one section only, the host adds its own `services.Configure<TOptions>(configuration.GetSection(...))` after the setup call, because a later configure step wins.

A host with only one role sets `Roles`: a consumer host takes the events into the inbox and routes them, and a publisher host sends the outgoing messages. A host that only calls the API clients sets `MsgHatchRoles.None`.

The example app of the repository shows a complete host with message types, channels, and stores: [`ExampleSetup.cs`](https://github.com/biliktamas79/MsgHatch/blob/main/examples/ExampleApp/ExampleSetup.cs).

## Message types

`AddMessage<TEvent>(name, version, json, configure)` registers one domain event as a message type. `name` is the name of the message type, and `version` is the content version of the event. `json` is the JSON type information of the event from a source-generated JSON context, so the package needs no reflection. In `configure`, the message builder sets these parts:
- `WithRouter<TRouter>()` selects the router, an `IMessageRouter<TEvent>`. The router gives the routes of one event: each recipient with its channel. `UseSubscriptions` of `MsgHatch.Subscriptions` selects the subscription router for each message type with no router of its own.
- `WithPayload<TPayload, TLoader>(p => ...)` loads the payload of the channels with an `IPayloadLoader<TEvent, TPayload>`. `WithEventPayload(p => ...)` gives the event itself as the payload.
- In the payload builder, a channel package registers its channel, for example `AsEmail(name)` of `MsgHatch.Channels.Email`, `AsSignalR(name, version, json)` of `MsgHatch.Channels.SignalR`, or `AsBroker(name, version, json)` of `MsgHatch.Channels.Broker`.
- `WithUpgrade<TOld>(version, json, upgrade)` reads an old content version of the event from the inbox.

## Send an event

A host resolves `INotificationService` in its own DI scope, for example the scope of an HTTP request or of a broker message. It gives each event a `MessageContext`:

[//]: # (snippet: accept)
```csharp
var accepted = await notifications.AcceptAsync(new OrderPlaced("1001", "u1"), new MessageContext(eventId), ct);
```

The service has three methods:
- `AcceptAsync` stores the event in the inbox of the tenant, and gives the inbox id. The inbox processor routes the event later, with retries. The message id of the context is the inbox id, so a second call with the same context stores nothing more.
- `ProcessAsync` routes and composes the event at once, and stores its outgoing messages in the outbox.
- `PreviewAsync` composes the outgoing messages as a test message, and stores and sends nothing.

Each method gives a `FailureOr` value. An event type with no registration gives `FailureTypes.NotFound`. A permanent error of one route fails only that route, and the result counts it. A route with a target that is not valid gives `FailureTypes.ValidationFailed` in this way: a kind that is not one of the 4 values of `DeliveryTargetKind`, a null id, or an empty id of a user or a company. An empty id stays valid for a tenant target and for an address target. A transient error of one route fails the event with that error, after the pipeline stored the messages of the other routes. The inbox or the broker then gives the event again, and only a route that failed before gives a new message. `MessageContext` holds the message id, the tenant, and the flags. A host with no tenants gives no tenant. `MessageFlags.Test` marks a test message. A test message goes through the same steps, and the test delivery of its channel decides what happens to it, by default `Suppress`.

## Tenants

A tenant service, for example a store, a router, or a composer, is a keyed service with a `TenantKey` key, so each tenant gets its own instance. The data of a message keeps its tenant: the context, the received message, and each outgoing message. A user id and a company id are unique only inside one tenant.

By default, all tenants share one storage. A storage package can give each tenant its own storage, for example `UseSqliteTenantStores` of `MsgHatch.Data.Sqlite`. A host selects one tenant source, which lists the tenants. `UseTenantSource<TTenantSource>()` selects a source of the host, which implements `ITenantSource`. `UseConfiguredTenants()` selects the tenants of the configuration: the list `Ids` of the section `Tenants` under the root, by default `MsgHatch:Tenants`. Its order is the order of the turns of the dispatch loops, and a change of the configuration counts with no restart:

[//]: # (snippet: tenants)
```csharp
services.AddMsgHatch()
    .UseInMemoryStores()
    .UseConfiguredTenants();
```

`UseStoredTenants()` selects the tenant registry: the tenants that an administrator keeps in the store of the host, through `ITenantRegistryStore`. Each store package registers its tenant registry store, for example `UseInMemoryStores`. The source reads the store through the tenant cache.

A second selection of a tenant source gives a setup error at the start of the host, and so does a storage for each tenant with no selected source, or `UseStoredTenants` with no tenant registry store. The management routes of the `.AspNetCore` packages ask the selected source with `ContainsAsync` for one tenant, also with one shared storage. The default reads the whole list, so a source that reads a database overrides `ContainsAsync` with a query of one tenant.

### Tenant cache

`UseStoredTenants` puts the tenant registry store behind a caching wrapper. The wrapper reads the list of the tenants through the cache, and searches one tenant in that list. On a miss it reads the store and sets the list. A tenant that the list does not have makes a lookup in the store, so a new tenant counts at once. A save or a delete goes to the store, and then removes the list, also after an error, an exception, or a cancel of the caller. A read that started before a change removes the list that it set, so the cache keeps no list from before the change. An error of the cache never fails a call: the wrapper reads the store, and logs the warning 2931. With the category `MsgHatch.Domain.Caching` at the level `Debug`, the log shows each hit (2932) and miss (2933) of the list, and each lookup of a tenant with its id and the result `cached`, `stored`, or `unknown` (2934).

The default backend keeps the list in the process for `Expiration`, by default 30 seconds. `MsgHatch.Caching.Hybrid` and `MsgHatch.Caching.FusionCache` give a backend on HybridCache or FusionCache, so the host can add a distributed level such as Redis, and with FusionCache a backplane. Then a change in one process reaches the cache of each process. `UseTenantCache` selects a backend also with no `UseStoredTenants`, so a host that only writes the tenants removes the list of the shared cache. After a change outside the library, for example a direct database update, call `ITenantCache.InvalidateAsync`, with the `TenantId` of the changed tenant when one tenant changed.

```mermaid
flowchart TB
    source["ITenantSource<br/>each request and dispatch turn"] --> logging
    queries["ITenantQueries<br/>admin reads"] --> logging
    commands["ITenantCommands<br/>admin writes"] --> logging
    logging["Logging wrapper"] --> caching["Caching wrapper<br/>reads through, writes invalidate"]
    caching -- "miss, lookup, write" --> store["ITenantRegistryStore<br/>file, SQLite, EF Core, MongoDB"]
    caching -- "get, set, remove" --> backend["ITenantCacheBackend<br/>in-process, HybridCache, FusionCache"]
    backend -. "set by the host" .-> redis["Redis<br/>distributed level, backplane"]
```

## Traffic monitoring

`UseTrafficMonitoring` counts the live traffic of the process with no load on the stores: each processed event, each failed try of an event, and each recorded try of an outgoing message, with the tenant, the message type, the channel, the outcome, and the test flag. A count allocates nothing in the steady state. The core registers no hosted service, so the host runs the monitor in its worker next to the dispatch loops:

[//]: # (snippet: traffic)
```csharp
services.AddMsgHatch()
    .UseInMemoryStores()
    .UseTrafficMonitoring();
```

[//]: # (snippet: traffic-run)
```csharp
await monitor.RunAsync(stoppingToken);
```

The monitor closes each second two seconds after its start, and keeps the closed seconds of each tenant for `HistorySeconds`. `ITrafficQueries.GetScopesAsync` gives the tenants and the companies that the traffic named. A watch adds no tenant and no company, and a watch of a tenant with no traffic gets an empty second for each closed second. `WatchAsync(tenant, company, ct)` gives the kept seconds of a tenant or of one company first, and then each closed second, until a cancel. An error is an item of the stream. The second of a company has the tries of its company targets, and with `MsgHatch.Subscriptions` also the tries of its users. The monitor calls `ITrafficScopeResolver.CompaniesOfAsync` one time for each tenant of a closed second, with the targets of the tries of that tenant, and keeps one row for each company, message type, channel, outcome, and test flag. A result with another count than the targets counts these tries with no company, and logs the Warning 3406. A resolver that throws counts these tries with no company too, and logs the Warning 3407 one time until a call for the tenant succeeds. The monitor counts only the traffic of its own process. `MapMsgHatchTraffic` of `MsgHatch.AspNetCore` streams the seconds to a SignalR client, for example the live traffic page of `MsgHatch.AdminUI.Blazor`.

## Health checks

`MsgHatch` gives five kinds of checks for `Microsoft.Extensions.Diagnostics.HealthChecks`. Each setup method adds one registration, and the host maps the endpoints:

[//]: # (snippet: health-checks)
```csharp
services.AddMsgHatch()
    .UseInMemoryStores()
    .WithDispatchHealthCheck(static o => o.Tags.Add("live"))
    .WithInboxStoreHealthCheck(static o => o.Tags.Add("ready"))
    .WithOutboxStoreHealthCheck(static o => o.Tags.Add("ready"))
    .WithOutboxBacklogHealthCheck(static o => o.Tags.Add("ready"));
```

| Setup method | Registration | Result |
|---|---|---|
| `WithDispatchHealthCheck` | `msghatch-dispatch` | Whether each dispatch loop of the process runs. A loop runs from the start of its `RunAsync` to its end, so a host that adds this check runs `IInboxProcessor.RunAsync` and `IOutboxDispatcher.RunAsync` in a worker. |
| `WithInboxStoreHealthCheck`, `WithOutboxStoreHealthCheck` | `msghatch-inbox-store`, `msghatch-outbox-store` | Whether the dispatch store answers, with `CheckHealthAsync` of its health role `IStoreHealthCheck`. |
| `WithOutboxBacklogHealthCheck` | `msghatch-outbox-backlog` | Whether a due message of a channel waits longer than `StuckAfter`, with the count and the age of each channel. |
| `WithChannelHealthCheck(channel)` | `msghatch-channel-{Channel}` | The stored state of the channel: up, down for errors, or paused. |

Each channel package has a short form of `WithChannelHealthCheck` with the id of its channel: `WithEmailHealthCheck`, `WithSignalRHealthCheck`, and `WithBrokerHealthCheck`. Call it after the setup method of the channel.

Each registration has the tag `msghatch` and the tag of its kind: `msghatch-dispatch`, `msghatch-store`, `msghatch-backlog`, or `msghatch-channel`. The `Tags` of the options add the tags of the host, for example `live` and `ready` for the probes of Kubernetes. Map them with `MapHealthChecks` of ASP.NET Core and a predicate on the tag. The dispatch check suits a liveness probe, because only a restart starts a loop that stopped. The other checks suit a readiness probe.

A result holds only names, states, error names, times, counts, and ages. It holds no tenant id, no message id, no note of a pause, and no text of an exception. A store that fails only in the storages of tenants gives `Degraded`, and the log has the tenant ids.

A store check and a channel check first read the last claim of the dispatch loops of this process. A claim newer than `TrafficWindow` gives the result with no store call. Else the check keeps its last result for `CacheDuration`:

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

A refresh waits for its store call at most 30 seconds. At the limit, the refresh ends with the store error `Unavailable`, and keeps the last result: a store check gives `FailureStatus`, and the backlog check and a channel check give their last result with `storeError` and the time of the last read. The store call gets no cancel, and keeps running. While it runs, no refresh calls the store again, and its result becomes the kept result at its end. With a storage for each tenant, the limit covers the check of all storages.

A channel check also checks the provider of an idle channel. When the last answer of the transport of the channel in this process is older than `ProviderCheckAfter`, a run starts one call of `ITransport.CheckHealthAsync` in the background, and gives its result with no wait. An answer is the end of each send, of each check of a down channel by the dispatch loop, of each `CheckChannelAsync`, and of each provider check. The provider check has a time limit of 30 seconds. A failed check marks an up channel down, and a check with no error brings a channel that is down for errors up, as `CheckChannelAsync` does. A paused channel, a host with no transport of the channel, and a null `ProviderCheckAfter` get no provider check.

A setup method of a check that reads a store that the host does not have, or a channel that the registry does not have, fails the startup validation.

The dispatch check has the options section `DispatchCheck` under the root, by default `MsgHatch:DispatchCheck`:

[//]: # (options: DispatchCheckOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Name` | `string` | `msghatch-dispatch` | Required. The name of the registration. |
| `Tags` | `IList<string>` | none | The tags of the host. A tag must not be empty or white space. The registration also has the tags `msghatch` and `msghatch-dispatch`. |
| `Timeout` | `TimeSpan?` | none | 1 millisecond to 5 minutes. The time limit of a run. |
| `FailureStatus` | `HealthStatus` | `Unhealthy` | `Unhealthy` or `Degraded`. The status when a dispatch loop does not run. |

[//]: # (snippet: dispatch-check-options)
```json
{
  "MsgHatch": {
    "DispatchCheck": {
      "Name": "dispatch-loops",
      "Tags": [ "live" ],
      "Timeout": "00:00:10",
      "FailureStatus": "Degraded"
    }
  }
}
```

The inbox store check and the outbox store check have the named options `Inbox` and `Outbox` in the section `StoreCheck` under the root, by default `MsgHatch:StoreCheck`:

[//]: # (options: StoreCheckOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Name` | `string` | `msghatch-inbox-store`, `msghatch-outbox-store` | Required. The name of the registration. |
| `Tags` | `IList<string>` | none | The tags of the host. A tag must not be empty or white space. The registration also has the tags `msghatch` and `msghatch-store`. |
| `Timeout` | `TimeSpan?` | none | 1 millisecond to 5 minutes. The time limit of a run. |
| `FailureStatus` | `HealthStatus` | `Unhealthy` | `Unhealthy` or `Degraded`. The status when the store fails in the system storage, throws, or does not answer within `Timeout`. |
| `CacheDuration` | `TimeSpan` | `00:00:05` | 0 to 5 minutes. The time that the check keeps the result of the store. 0 turns the cache off. |
| `TrafficWindow` | `TimeSpan` | `00:01:00` | 0 to 1 hour. The greatest age of a successful claim of a loop of the store that the check accepts in place of a store call. 0 turns this off. |

[//]: # (snippet: store-check-options)
```json
{
  "MsgHatch": {
    "StoreCheck": {
      "Inbox": {
        "Name": "inbox-database",
        "Tags": [ "ready" ],
        "Timeout": "00:00:10",
        "FailureStatus": "Degraded",
        "CacheDuration": "00:00:10",
        "TrafficWindow": "00:02:00"
      },
      "Outbox": {
        "Name": "outbox-database",
        "CacheDuration": "00:00:20"
      }
    }
  }
}
```

The backlog check has the options section `BacklogCheck` under the root, by default `MsgHatch:BacklogCheck`:

[//]: # (options: BacklogCheckOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Name` | `string` | `msghatch-outbox-backlog` | Required. The name of the registration. |
| `Tags` | `IList<string>` | none | The tags of the host. A tag must not be empty or white space. The registration also has the tags `msghatch` and `msghatch-backlog`. |
| `Timeout` | `TimeSpan?` | none | 1 millisecond to 5 minutes. The time limit of a run. |
| `CacheDuration` | `TimeSpan` | `00:01:00` | 0 to 5 minutes. The time that the check keeps the counts. A count reads each pending message. 0 turns the cache off. |
| `StuckAfter` | `TimeSpan` | `00:15:00` | 1 minute to 1 day. The greatest age of the oldest due message of a channel with the status `Healthy`. |

[//]: # (snippet: backlog-check-options)
```json
{
  "MsgHatch": {
    "BacklogCheck": {
      "Name": "outbox-backlog-age",
      "Tags": [ "ready" ],
      "Timeout": "00:00:20",
      "CacheDuration": "00:02:00",
      "StuckAfter": "00:30:00"
    }
  }
}
```

A channel check has the named options of the channel name in the section `ChannelCheck` under the root, by default `MsgHatch:ChannelCheck`:

[//]: # (options: ChannelCheckOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Name` | `string` | `msghatch-channel-{Channel}` | Required. The name of the registration. |
| `Tags` | `IList<string>` | none | The tags of the host. A tag must not be empty or white space. The registration also has the tags `msghatch` and `msghatch-channel`. |
| `Timeout` | `TimeSpan?` | none | 1 millisecond to 5 minutes. The time limit of a run. |
| `DownStatus` | `HealthStatus` | `Degraded` | `Unhealthy` or `Degraded`. The status of a channel that is down for errors. |
| `CacheDuration` | `TimeSpan` | `00:00:05` | 0 to 5 minutes. The time that the check keeps the state that it read. 0 turns the cache off. |
| `TrafficWindow` | `TimeSpan` | `00:01:00` | 0 to 1 hour. The greatest age of a claim of the outbox loop of the channel whose down state the check accepts in place of a store call. 0 turns this off. |
| `ProviderCheckAfter` | `TimeSpan?` | `00:05:00` | 1 minute to 1 day. The greatest age of the last answer of the provider before a run starts a provider check. Only code sets null, which turns the provider check off. |

[//]: # (snippet: channel-check-options)
```json
{
  "MsgHatch": {
    "ChannelCheck": {
      "Email": {
        "Name": "email-channel",
        "Tags": [ "ready" ],
        "Timeout": "00:00:15",
        "DownStatus": "Unhealthy",
        "CacheDuration": "00:00:10",
        "TrafficWindow": "00:02:00",
        "ProviderCheckAfter": "00:10:00"
      }
    }
  }
}
```

## Traces and logs

A host turns on the traces and the metrics of MsgHatch in its OpenTelemetry setup with `AddSource(MsgHatchTelemetry.SourceName)` and `AddMeter(MsgHatchTelemetry.MeterName)`. The `process` span of `ProcessAsync` is a child of the current span, for example the span of an HTTP request. Each `send` span starts a new trace, with a link to the trace context of its outgoing message.

The `process` span of the inbox processor follows `InboxTrace` of `TelemetryOptions`:
- `Link`, the default, starts a new trace with a link to the trace context that `AcceptAsync` stored. The messaging semantic conventions recommend this mode.
- `Parent` makes the span of the first try of a message a child of the stored trace context, with a link to that context, and a link to the current span of the loop when it has one. So a backend that builds a trace only from the parent ids, for example Seq, shows the request and the inbox stage in one trace. A retry starts a new trace with a link, as in the link mode, so the hours of the retries do not stretch the trace of the request.

[//]: # (snippet: telemetry)
```csharp
services.AddMsgHatch()
    .UseInMemoryStores()
    .ConfigureTelemetry(o => o.InboxTrace = InboxTraceMode.Parent);
```

The parent mode has these trade-offs:
- The sampling decision of the caller also applies to the inbox stage. A stored context with the flag "not sampled" gives a span that the OpenTelemetry SDK does not record, and the outgoing messages carry the id of that span with the same flag.
- A retry is a trace of its own, so the first try and a retry of the same message look different.
- A tail sampler that waits a fixed time for the spans of a trace can decide before a late `process` span arrives, for example after a long wait in the inbox.

When the inbox processor starts no span, because no listener samples it, each outgoing message gets the stored trace context of its received message. So a later send links to the trace of the caller, also in a process with no listener on the source `MsgHatch`.

The inbox loop and the outbox loop of each channel begin the logger scope `LinkedTraceId` for each claimed message with a stored trace context. Its value is the trace id of that context, as 32 lowercase hexadecimal characters: the trace of the request for the inbox stage of an `AcceptAsync`, and the trace of the `process` span for a send. Each log record of the work of the message gets it: the events of MsgHatch, of the channel packages, of the router, and of the template engines, and the records of host code and of the libraries that the work calls. So the Seq query `@TraceId = 'A' or LinkedTraceId = 'A'` finds the logs of the trace `A` and of the stage after it. With the parent mode, the sends of the first try of an inbox message are also in the result. A message with no stored context begins no scope.

A provider writes the property only when it writes scopes:
- The OpenTelemetry logging provider needs `IncludeScopes = true`, in `AddOpenTelemetry` of the logging builder or in the section `Logging:OpenTelemetry`. Its OTLP exporter then writes the property as an attribute of the log record.
- `Serilog.Extensions.Logging` adds the property to each event with no setting.
- The console provider needs `IncludeScopes = true`, for example in `AddSimpleConsole`, and then writes `LinkedTraceId:{id}`.

A scope allocates 152 B for each message in the dispatch benchmark, which has a provider that takes the scopes and writes no record. With the OpenTelemetry provider, a scope allocated 208 B, and with no logger nothing. The scope makes the text of the trace id only when a provider reads it.

## Stop of the host

The host starts `RunAsync` of each dispatcher from its own `BackgroundService`. At `SIGTERM`, for example from `docker stop` or from Kubernetes, the .NET host cancels the token of the loops. It then waits for each hosted service for up to `HostOptions.ShutdownTimeout`, 30 seconds by default, and disposes the services.

At the stop, each loop releases at once each claimed message that no worker started, so a loop of another process can claim it. At the same time, the loops record the result of each finished send or pipeline. The records and the release have 5 seconds. The container runtime sends `SIGKILL` when its grace period ends. After `SIGKILL`, no record, no release, and no `Dispose` runs. A claimed message then waits for the end of its lease, and a finished send with no record goes again after the lease.

Each claim adds 1 to the claim count of a message, and each release subtracts 1. A message with more than 5 claims that end with no recorded try gets no more send and no more pipeline run. The outbox loop records a final try with `FailureTypes.TooManyClaims`, the inbox loop fails the message with the same error type, and the log has the Error event 1411 or 1412. So a message whose work stops the process, or whose try the store cannot record, ends after 5 such claims. A retry of the delivery management gives the message its 5 claims again.

When the record of a send that succeeded fails 2 times, the outbox loop keeps the try in the memory of the process, and logs the Error event 1410. The next claim of that message in the same process records the kept try, and sends nothing. The loop of a channel keeps at most 256 tries. Another process has no kept try, and sends the message again.

Give the container a grace period that is longer than the stop of the host:

- Make the grace period longer than `ShutdownTimeout`, plus the time of the `Dispose` calls, plus the time of a `preStop` hook of Kubernetes.
- Docker and Docker Compose wait only 10 seconds by default. Kubernetes waits 30 seconds, and this time includes the `preStop` hook. Both are too short for the default `ShutdownTimeout` of 30 seconds.
- Set `ShutdownTimeout` to 20 seconds with `services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(20))`. Set a grace period of 30 seconds: `stop_grace_period: 30s` in a Compose file, `docker stop --time 30`, or `terminationGracePeriodSeconds: 30` in the pod spec, which is the default of Kubernetes. A stop that ends sooner does not wait for the grace period.
- If the platform does not let you change the grace period, set a shorter `ShutdownTimeout`. Make it shorter than the grace period less the time of the `Dispose` calls, and longer than 5 seconds.
- Set the connect timeout of the connection string of each store, for example `Timeout` of Npgsql. A call that ignores its token waits for a store that does not answer until this timeout.
- Start the host with the exec form, for example `ENTRYPOINT ["dotnet", "App.dll"]`. With the shell form, the shell is process 1. It does not pass `SIGTERM` on, so the host gets only `SIGKILL`.

The grace period of 30 seconds leaves 10 seconds for the `Dispose` calls. When their servers do not answer, the SMTP pool takes at most 2 seconds of them, and the PostgreSQL signal at most 5 seconds. The other dispatch signals write their waiting notifications for at most 2 seconds.

## Attachment files

An email can send files. The files are in the attachment store `IAttachmentStore`, and the outbox keeps only the key of each file, so a database outbox holds no binary data. `UseFileAttachmentStore` of `MsgHatch.Data.FileSystem` keeps the files in a folder, and `UseInMemoryAttachmentStore` keeps them in memory for tests and demos. Each process that composes emails and each process that sends them needs the same store.

A channel registration that can attach files calls `AddAttachmentContentType` with its content type. The startup validation then needs two things:

- An attachment store.
- An `Expiry` in the retry options of the content type, for example in the section `MsgHatch:Retry:Email:InvoiceEmail`. A message is never sent after its expiry, so the expiry limits the time in which an email can need its files.

`PurgeAsync` of `IDeliveryCommands` also purges the attachment store. It keeps each file for at least 31 days: it deletes each day of files that ends at or before the earlier of `finishedBeforeUtc` and the current time less 31 days. An `Expiry` is at most 30 days, so a purge with a short retention deletes no file of an email that can still go out. `DeletedMessages.AttachmentDays` gives the number of deleted days. A host with no attachment store purges only the messages.

A static file of the templates, for example the terms of use of `WithStaticAttachments()` of `MsgHatch.Channels.Email`, goes into the store as a version with `SaveStaticAsync`: one folder for each file of a template store, company, and language, with the versions 1, 2, and so on. The same content as the newest version gives that version, so a static file is copied one time for each change, not for each email. A waiting email keeps the bytes of its version, also when an operator changes the file. The purge deletes each version whose next version was written before the same cutoff, and always keeps the highest version. `DeletedMessages.StaticVersions` gives the number of deleted versions. The last version of a removed file stays in the store. Delete its folder by hand, and then restart each process that composes emails, because a process keeps the hash of each version.

## Extension points

A host or a package replaces a part of MsgHatch through one interface and its setup method. The store, channel, and signal packages call these setup methods in their own `Use...` methods.

| Interface | Part | Setup method |
|---|---|---|
| `IMessageRouter<TEvent>` | The routes of one event. | `WithRouter`, or `UseRouter` with an `IOpenRouterFactory` for each message type with no router of its own |
| `IPayloadLoader<TEvent, TPayload>` | The payload of the channels. | `WithPayload` or `UsePayloadLoader` |
| `IEnvelopeComposer<TEvent, TEnvelope>` | The envelope of one channel. | `AsChannel`, which a channel package calls |
| `ITransport` | The send of the outgoing messages of one channel. | `UseTransport` |
| `IInboxStore`, `IOutboxStore` | The messages of one tenant: add, read, count, retry, and cancel. | `UseInboxStore`, `UseOutboxStore` |
| `IInboxDispatchStore`, `IOutboxDispatchStore` | The dispatch role: the claims with their claim count, the results, and the release of a claimed message that did not start of the dispatch loops, for all tenants. A store also implements each other role of its side. | `UseInboxDispatchStore`, `UseOutboxDispatchStore` |
| `IInboxHousekeepingStore`, `IOutboxHousekeepingStore` | The housekeeping role: the delete of the test data and the purge of the finished messages of all tenants. | The setup method of the dispatch store |
| `IChannelStateStore` | The channel state role of the outbox: the state rows of the channels, and the counts of all tenants. | `UseOutboxDispatchStore` |
| `IStoreHealthCheck` | The health role of both sides: the check of a dispatch store for the store checks. It has no registration of its own. | The setup method of the dispatch store |
| `IAttachmentStore` | The attachment files of the emails: the save, the versions of the static files, the read, and the purge by day and by version. | `UseAttachmentStore`, `UseInMemoryAttachmentStore`, or `UseFileAttachmentStore` of `MsgHatch.Data.FileSystem` |
| `IRegistrySettingsStore` | The stored settings of the channels and the message types. | `UseRegistrySettingsStore` |
| `ITenantRegistryStore` | The tenants of the tenant registry. | `UseTenantRegistryStore` |
| `ITenantCacheBackend` | The cache of the stored tenants. | `UseTenantCache`, which `UseHybridTenantCache` and `UseFusionTenantCache` call |
| `IDispatchSignal` | The wake-up of the dispatch loops in other processes. | `UseDispatchSignal` |
| `ITenantSource` | The tenants of a storage for each tenant, and the known tenants of the management routes. | `UseTenantSource` |
| `IExceptionClassifier<TClient>` | The mapping of an exception of a library that the client package does not reference. | `AddExceptionClassifier` |
| `ITrafficQueries` | The scopes and the closed seconds of the live traffic. | `UseTrafficQueries`, for example the client of a traffic hub |
| `ITrafficScopeResolver` | The companies of the targets of the tries of a tenant, with one call for each tenant of a closed second, for the seconds of a company. | `UseSubscriptions`, or a `Replace` of the singleton after the setup calls |

Each store and each transport returns a `Failure` for a failure, and does not throw. A second selection of a store or of the dispatch signal gives a setup error at the start of the host.

The container disposes an object of the host that a factory of these setup methods returns as it does with no wrapper: the logging, caching, and traffic wrappers forward `Dispose` and `DisposeAsync` to it, with logging on and with logging off. A sync dispose of the provider throws `InvalidOperationException` for an object with only `IAsyncDisposable`. The router, the payload loader, and the template engine are services of the scope of each received message, and their logging wrappers forward no dispose. So such an object of the host takes its disposable parts from the scope, for example a `DbContext` that the host registers.

## Performance

The benchmarks of the repository give these figures for version 0.28.2. They ran with BenchmarkDotNet 0.15.8 on .NET 10.0.16 in Release, on an AMD Ryzen AI 7 350 with 8 cores and Windows 11. Each router, composer, store, and transport of a benchmark gives a result that it made before the measurement. So the figures show only the cost of MsgHatch, and a real store or transport adds its own time and bytes. The allocated bytes include the bytes of all threads.

| Operation | Mean time | Per second | Allocated |
|---|---|---|---|
| `INotificationService.ProcessAsync` of one event with 1 route, on the in-memory stores | 1.12 µs | 900,000 | 688 B |
| `ProcessAsync` of one event with 100 routes | 26.0 µs | 38,000 | 30,793 B |
| `ProcessAsync` of one event with 10,000 routes | 4,330 µs | 230 | 3,004,467 B |
| One send of `IOutboxDispatcher.DispatchPendingAsync`, in a batch of 100 messages | 0.21 µs | 4,900,000 | 128 B |
| One send of `DispatchPendingAsync`, with a transport that ends asynchronously | 0.30 µs | 3,300,000 | 310 B |
| One send of `IOutboxDispatcher.RunAsync`, in a batch of 100 messages that a signal wakes | 0.94 µs | 1,100,000 | 234 B |
| One claim of the in-memory outbox, next to 10,000 finished messages | 0.18 µs | 5,600,000 | 936 B |
| One store call through the logging wrapper, with the Debug level off | 0.06 µs | 17,000,000 | 0 B |
| One count of the traffic monitoring | 0.04 µs | 28,000,000 | 0 B |
| One second of the traffic monitor for one tenant with one try and a resolver, with the wait for the closed second on a watch | 2.46 µs | 410,000 | 5,444 B |
| `DeterministicId.Create` | 0.25 µs | 3,900,000 | 0 B |

The column "Per second" is 1 divided by the mean time, rounded to two significant digits. It is the number of operations in one second. Each operation runs on one thread, except a send, which runs on the up to 8 workers of the default `MaxDegreeOfParallelism`. The figure includes no real store and no real transport. A host with a real store and a real transport gets fewer operations in one second.

Each further route of an event allocates about 300 B. The bytes of one send are the publish try, and a share of the claim of its batch.

The traffic monitor keeps about 53 B for a closed second of a tenant with no traffic in that second. It keeps about 453 B for a busy second with 2 received rows and 6 outgoing rows. So with the default `HistorySeconds` of 600, a busy tenant keeps about 270 KB. A tenant with no traffic in its kept seconds and no watcher keeps no memory.

## Options

[//]: # (options: MsgHatchOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `DefaultLanguage` | `string` | `en` | Required. The name of a predefined culture of .NET, spelled as the culture spells it with hyphens and no underscore, for example `hu-HU`. The language when no other rule gives one. |
| `EnableLogging` | `bool` | `true` | Adds or removes all logging wrappers. |
| `Roles` | `MsgHatchRoles` | `Consumer, Publisher` | The roles of the host. |

[//]: # (snippet: msghatch-options)
```json
{
  "MsgHatch": {
    "DefaultLanguage": "hu-HU",
    "EnableLogging": false,
    "Roles": "Publisher"
  }
}
```

The dispatch loop of the inbox has the options `InboxOptions` with the name `Inbox`, and the dispatch loops of the outbox have the options `OutboxOptions` with the name `Outbox`, in the section `Dispatch` under the root, by default `MsgHatch:Dispatch:Inbox` and `MsgHatch:Dispatch:Outbox`. Both derive from `DispatchOptions`. `ConfigureInboxDispatch` and `ConfigureOutboxDispatch` change them in code. `OutboxOptions` has each row of this table except `UnknownTenant`:

[//]: # (options: InboxOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `MaxDegreeOfParallelism` | `int` | `8` | 1 to 256. The send workers of each dispatch loop. |
| `QueueCapacity` | `int` | `16` | 1 to 4096, and at least `MaxDegreeOfParallelism`. |
| `Lease` | `TimeSpan` | `00:01:00` | 5 seconds to 1 hour. The lease of a claimed message. A stop releases each claimed message that no worker started, so that message does not wait for the end of its lease. |
| `LeaseSafetyMargin` | `TimeSpan` | `00:00:10` | 0 to 30 minutes, and less than `Lease`. A worker skips a message whose lease ends within this time, and releases it. A batch of `DispatchPendingAsync` or `ProcessPendingAsync` starts no such message: it releases the message, which gets no send and no try, and counts only in `DispatchSummary.Claimed`. A released claim does not count for the claim limit. |
| `PollInterval` | `TimeSpan` | `00:00:01` | 10 milliseconds to 10 minutes. The first poll delay after an empty claim. |
| `MaxPollInterval` | `TimeSpan` | `00:00:30` | 10 milliseconds to 1 hour, and not less than `PollInterval`. |
| `EnablePolling` | `bool` | `true` | Set it to false only where a signal reaches each loop, for example in one process. |
| `UnknownTenant` | `UnknownTenantHandling` | `Refuse` | What `AcceptAsync` and `ProcessAsync` do with an event of a tenant that the `ITenantSource` of the host does not know. `Refuse` gives `FailureTypes.NotFound`, stores nothing, and resolves no keyed service of that tenant. `Store` stores the message in the store of that tenant, and logs the Warning event 1014, but it keeps the growth of the keyed services for each new tenant id. With `Refuse`, an error of the tenant source ends the call with that error. A host with no tenant source and an event with no tenant get no check. |

[//]: # (snippet: dispatch-options)
```json
{
  "MsgHatch": {
    "Dispatch": {
      "Inbox": {
        "MaxDegreeOfParallelism": 4,
        "QueueCapacity": 32,
        "Lease": "00:02:00",
        "LeaseSafetyMargin": "00:00:20",
        "PollInterval": "00:00:02",
        "MaxPollInterval": "00:01:00",
        "EnablePolling": false,
        "UnknownTenant": "Store"
      },
      "Outbox": {
        "MaxDegreeOfParallelism": 16,
        "PollInterval": "00:00:02"
      }
    }
  }
}
```

The retries have the named options `Inbox`, a channel name, or the content type of one registration in the section `Retry` under the root, by default `MsgHatch:Retry`:

[//]: # (options: RetryOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `MaxTryCount` | `int` | `8` | 1 to 100. The maximum number of tries of one message. |
| `BaseDelay` | `TimeSpan` | `00:00:05` | 1 millisecond to 1 hour. The delay after the first failed try. |
| `MaxDelay` | `TimeSpan` | `00:15:00` | 1 second to 7 days, and not less than `BaseDelay`. |
| `Expiry` | `TimeSpan?` | none | 1 second to 30 days. The time after the accept of the event after which a message is not sent. Not for `Inbox`. |

[//]: # (snippet: retry-options)
```json
{
  "MsgHatch": {
    "Retry": {
      "Inbox": {
        "MaxTryCount": 10,
        "BaseDelay": "00:00:10",
        "MaxDelay": "00:30:00"
      },
      "Email": {
        "MaxTryCount": 5,
        "BaseDelay": "00:00:02",
        "MaxDelay": "00:10:00",
        "Expiry": "1.00:00:00"
      }
    }
  }
}
```

The automatic down state of a channel has the named options of the channel name in the section `ChannelDown` under the root, by default `MsgHatch:ChannelDown`:

[//]: # (options: ChannelDownOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `ErrorThreshold` | `int` | `5` | 1 to 1000. The transient errors in a row after which a dispatch loop marks the channel down. |
| `CheckInterval` | `TimeSpan` | `00:00:30` | 1 second to 1 hour. The time between two health checks of a down channel. |

[//]: # (snippet: channel-down-options)
```json
{
  "MsgHatch": {
    "ChannelDown": {
      "Email": {
        "ErrorThreshold": 3,
        "CheckInterval": "00:01:00"
      }
    }
  }
}
```

A test message, with `MessageFlags.Test`, follows the named options of the channel name in the section `TestDelivery` under the root, by default `MsgHatch:TestDelivery`:

[//]: # (options: TestDeliveryOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Mode` | `TestDeliveryMode` | `Suppress` | How the channel handles a test message. |
| `RedirectTo` | `string?` | none | At most 256 characters. The test address or group of the mode `Redirect`, which needs it. |

[//]: # (snippet: test-delivery-options)
```json
{
  "MsgHatch": {
    "TestDelivery": {
      "SignalR": {
        "Mode": "Redirect",
        "RedirectTo": "qa-team"
      }
    }
  }
}
```

The stored registry, of `UseStoredRegistry`, reads its settings again after an interval. Its section is `Registry` under the root, by default `MsgHatch:Registry`:

[//]: # (options: RegistryOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `RefreshInterval` | `TimeSpan` | `00:00:30` | 1 second to 1 hour. A write of another process is visible after it. |

[//]: # (snippet: registry-options)
```json
{
  "MsgHatch": {
    "Registry": {
      "RefreshInterval": "00:01:00"
    }
  }
}
```

The traffic monitoring of `UseTrafficMonitoring` keeps its closed seconds for an interval. Its section is `Traffic` under the root, by default `MsgHatch:Traffic`:

[//]: # (options: TrafficOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `HistorySeconds` | `int` | `600` | 60 to 3600. The closed seconds that the monitor keeps for each tenant. |

[//]: # (snippet: traffic)
```json
{
  "MsgHatch": {
    "Traffic": {
      "HistorySeconds": 900
    }
  }
}
```

The tenant cache of `UseStoredTenants` and `UseTenantCache`. Its section is `TenantCache` under the root, by default `MsgHatch:TenantCache`:

[//]: # (options: TenantCacheOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Expiration` | `TimeSpan` | `00:00:30` | 1 second to 1 hour. A change in another process with no shared cache counts after it. |
| `KeyPrefix` | `string` | `msghatch:tenants` | Letters, digits, `:`, `_`, and `-` only. The start of the cache key. |

[//]: # (snippet: tenant-cache-options)
```json
{
  "MsgHatch": {
    "TenantCache": {
      "Expiration": "00:01:00",
      "KeyPrefix": "shop:tenants"
    }
  }
}
```

The tenants of `UseConfiguredTenants` are in the section `Tenants` under the root, by default `MsgHatch:Tenants`:

[//]: # (options: ConfiguredTenantOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Ids` | `IList<string>` | empty | Each id is a valid tenant id, and is in the list one time. The order of the turns of the dispatch loops. An empty list is valid. |

[//]: # (snippet: tenants)
```json
{
  "MsgHatch": {
    "Tenants": {
      "Ids": [ "north", "south" ]
    }
  }
}
```

The traces of the inbox stage have the section `Telemetry` under the root, by default `MsgHatch:Telemetry`. `ConfigureTelemetry` changes them in code, and a value from code wins:

[//]: # (options: TelemetryOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `InboxTrace` | `InboxTraceMode` | `Link` | `Link` or `Parent`. A value that the enum does not define fails. The trace of the `process` span of the inbox processor. |

[//]: # (snippet: telemetry)
```json
{
  "MsgHatch": {
    "Telemetry": {
      "InboxTrace": "Parent"
    }
  }
}
```

The sections of a channel under the root, for example `Retry:Email`, `ChannelDown:Email`, and `TestDelivery:Email`, by default `MsgHatch:Retry:Email`, `MsgHatch:ChannelDown:Email`, and `MsgHatch:TestDelivery:Email`, bind for each message type that the host registers on that channel.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Templates](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates)
- [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions)
- [MsgHatch.Channels.Email](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Email)
- [MsgHatch.Data.Sqlite](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Data.Sqlite)
