# MsgHatch.Domain

The core of [MsgHatch](https://github.com/biliktamas79/MsgHatch), a .NET library for message routing, message templates, and delivery through an inbox and an outbox. The package has:
- The DI builder `AddMsgHatch` and the registration of the message types.
- The router contract `IMessageRouter<TEvent>`, the payload loader contract, and the composer contract of the channels.
- The inbox processor and the outbox dispatcher: dispatch loops with leases, retries, expiry, and the down state of a channel.
- The store contracts, the in-memory stores, the registries of the channels and the message types, and the dispatch signal in one process.
- The delivery management API, the registry API, and the tenant API (`IDeliveryQueries`, `IDeliveryCommands`, `IRegistryQueries`, `IRegistryCommands`, `ITenantQueries`, and `ITenantCommands`).
- The traces and the metrics of `MsgHatchTelemetry`.
- The traffic monitoring: the counts of the dispatch stores, the closed seconds of each tenant, and `ITrafficQueries`.

A host adds a channel package (for example `MsgHatch.Channels.Email`), a store package (for example `MsgHatch.Data.Sqlite`), and a router (for example `MsgHatch.Subscriptions`).

MsgHatch needs the ICU culture data of .NET, because it checks each language against the predefined cultures. A host with `InvariantGlobalization` has no predefined culture, so the check of `DefaultLanguage` fails at the start. Set `InvariantGlobalization` to false in the project of the host (B-14, G-15).

## Install

```shell
dotnet add package MsgHatch.Domain
```

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch(o => o.DefaultLanguage = "hu")
    .UseInMemoryStores();
```

`AddMsgHatch` binds `MsgHatchOptions` from the root of the configuration sections of MsgHatch, by default the section `MsgHatch`, and validates all options at the start of the host. A value from code wins over the configuration, also when the host calls `AddMsgHatch` more than one time. The in-memory stores are not durable: a restart loses each message in the inbox or the outbox, so use them only for tests and demos.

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
var accepted = await notifications.AcceptAsync(new TestEvent("order 1001"), new MessageContext(eventId), ct);
```

The service has three methods:
- `AcceptAsync` stores the event in the inbox of the tenant, and gives the inbox id. The inbox processor routes the event later, with retries. The message id of the context is the inbox id, so a second call with the same context stores nothing more.
- `ProcessAsync` routes and composes the event at once, and stores its outgoing messages in the outbox.
- `PreviewAsync` composes the outgoing messages as a test message, and stores and sends nothing.

Each method gives an `ErrorOr` value. An event type with no registration gives `Errors.NotFound`. `MessageContext` holds the message id, the tenant, and the flags. A host with no tenants gives no tenant. `MessageFlags.Test` marks a test message. A test message goes through the same steps, and the test delivery of its channel decides what happens to it, by default `Suppress`.

## Tenants

A tenant service, for example a store, a router, or a composer, is a keyed service with a `TenantKey` key, so each tenant gets its own instance. The data of a message keeps its tenant: the context, the received message, and each outgoing message. A user id and a company id are unique only inside one tenant.

By default, all tenants share one storage. A storage package can give each tenant its own storage, for example `UseSqliteTenantStores` of `MsgHatch.Data.Sqlite`. A host selects one tenant source, which lists the tenants (D393). `UseTenantSource<TTenantSource>()` selects a source of the host, which implements `ITenantSource`. `UseConfiguredTenants()` selects the tenants of the configuration: the list `Ids` of the section `Tenants` under the root, by default `MsgHatch:Tenants` (D392). Its order is the order of the turns of the dispatch loops, and a change of the configuration counts with no restart:

[//]: # (snippet: tenants)
```csharp
services.AddMsgHatch()
    .UseInMemoryStores()
    .UseConfiguredTenants();
```

`UseStoredTenants()` selects the tenant registry: the tenants that an administrator keeps in the store of the host, through `ITenantRegistryStore` (D391). Each store package registers its tenant registry store, for example `UseInMemoryStores`. The source reads the store through the tenant cache (D412).

A second selection of a tenant source gives a setup error at the start of the host, and so does a storage for each tenant with no selected source, or `UseStoredTenants` with no tenant registry store. The management routes of the `.AspNetCore` packages ask the selected source with `ContainsAsync` for one tenant, also with one shared storage. The default reads the whole list, so a source that reads a database overrides `ContainsAsync` with a query of one tenant.

### Tenant cache

`UseStoredTenants` puts the tenant registry store behind a caching wrapper (D412). The wrapper reads the list of the tenants through the cache, and searches one tenant in that list. On a miss it reads the store and sets the list. A tenant that the list does not have makes a lookup in the store, so a new tenant counts at once. A save or a delete goes to the store, and then removes the list, also after an error. A read that started before a change removes the list that it set, so the cache keeps no list from before the change. An error of the cache never fails a call: the wrapper reads the store, and logs the warning 2931. With the category `MsgHatch.Domain.Caching` at the level `Debug`, the log shows each hit (2932) and miss (2933) of the list, and each lookup of a tenant with its id and the result `cached`, `stored`, or `unknown` (2934).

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

The monitor closes each second two seconds after its start, and keeps the closed seconds of each tenant for `HistorySeconds`. `ITrafficQueries.GetScopesAsync` gives the tenants and the companies that the traffic named. A watch adds no tenant and no company, and a watch of a tenant with no traffic gets an empty second for each closed second. `WatchAsync(tenant, company, ct)` gives the kept seconds of a tenant or of one company first, and then each closed second, until a cancel. An error is an item of the stream. The second of a company has the tries of its company targets, and with `MsgHatch.Subscriptions` also the tries of its users. The monitor counts only the traffic of its own process. `MapMsgHatchTraffic` of `MsgHatch.AspNetCore` streams the seconds to a SignalR client, for example the live traffic page of `MsgHatch.AdminUI`.

## Health checks

`MsgHatch.Domain` gives five kinds of checks for `Microsoft.Extensions.Diagnostics.HealthChecks` (D430). Each setup method adds one registration, and the host maps the endpoints:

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
| `WithInboxStoreHealthCheck`, `WithOutboxStoreHealthCheck` | `msghatch-inbox-store`, `msghatch-outbox-store` | Whether the dispatch store answers, with its `CheckHealthAsync` (D441). |
| `WithOutboxBacklogHealthCheck` | `msghatch-outbox-backlog` | Whether a due message of a channel waits longer than `StuckAfter`, with the count and the age of each channel. |
| `WithChannelHealthCheck(channel)` | `msghatch-channel-{Channel}` | The stored state of the channel: up, down for errors, or paused. |

Each channel package has a short form of `WithChannelHealthCheck` with the id of its channel: `WithEmailHealthCheck`, `WithSignalRHealthCheck`, and `WithBrokerHealthCheck`. Call it after the setup method of the channel.

Each registration has the tag `msghatch` and the tag of its kind: `msghatch-dispatch`, `msghatch-store`, `msghatch-backlog`, or `msghatch-channel`. The `Tags` of the options add the tags of the host, for example `live` and `ready` for the probes of Kubernetes. Map them with `MapHealthChecks` of ASP.NET Core and a predicate on the tag. The dispatch check suits a liveness probe, because only a restart starts a loop that stopped. The other checks suit a readiness probe.

A result holds only names, states, error names, times, counts, and ages (D433). It holds no tenant id, no message id, no note of a pause, and no text of an exception. A store that fails only in the storages of tenants gives `Degraded`, and the log has the tenant ids (D431, D438).

A store check and a channel check first read the last claim of the dispatch loops of this process. A claim newer than `TrafficWindow` gives the result with no store call. Else the check keeps its last result for `CacheDuration` (D434):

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
    answers -- "no, in the system storage" --> failure["FailureStatus"]
    answers -- "no, only in tenant storages" --> tenants["Degraded, and the log has the tenant ids"]
    answers -- yes --> failedClaim{"The last claim failed?"}
    failedClaim -- yes --> claimError["Degraded with claimError"]
    failedClaim -- no --> healthy["Healthy"]
```

A channel check also checks the provider of an idle channel (D437). When the last answer of the transport of the channel in this process is older than `ProviderCheckAfter`, a run starts one call of `ITransport.CheckHealthAsync` in the background, and gives its result with no wait. An answer is the end of each send, of each check of a down channel by the dispatch loop, of each `CheckChannelAsync`, and of each provider check. The provider check has a time limit of 30 seconds. A failed check marks an up channel down, and a check with no error brings a channel that is down for errors up, as `CheckChannelAsync` does. A paused channel, a host with no transport of the channel, and a null `ProviderCheckAfter` get no provider check.

A setup method of a check that reads a store that the host does not have, or a channel that the registry does not have, fails the startup validation (D432).

The dispatch check has the options section `DispatchCheck` under the root, by default `MsgHatch:DispatchCheck`:

[//]: # (options: DispatchCheckOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Name` | `string` | `msghatch-dispatch` | Required. The name of the registration. |
| `Tags` | `IList<string>` | none | The tags of the host. A tag must not be empty or white space. The registration also has the tags `msghatch` and `msghatch-dispatch`. |
| `Timeout` | `TimeSpan?` | none | 1 millisecond to 5 minutes. The time limit of a run. |
| `FailureStatus` | `HealthStatus` | `Unhealthy` | `Unhealthy` or `Degraded`. The status when a dispatch loop does not run. |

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

The backlog check has the options section `BacklogCheck` under the root, by default `MsgHatch:BacklogCheck`:

[//]: # (options: BacklogCheckOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Name` | `string` | `msghatch-outbox-backlog` | Required. The name of the registration. |
| `Tags` | `IList<string>` | none | The tags of the host. A tag must not be empty or white space. The registration also has the tags `msghatch` and `msghatch-backlog`. |
| `Timeout` | `TimeSpan?` | none | 1 millisecond to 5 minutes. The time limit of a run. |
| `CacheDuration` | `TimeSpan` | `00:01:00` | 0 to 5 minutes. The time that the check keeps the counts. A count reads each pending message. 0 turns the cache off. |
| `StuckAfter` | `TimeSpan` | `00:15:00` | 1 minute to 1 day. The greatest age of the oldest due message of a channel with the status `Healthy`. |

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

## Traces and logs

A host turns on the traces and the metrics of MsgHatch in its OpenTelemetry setup with `AddSource(MsgHatchTelemetry.SourceName)` and `AddMeter(MsgHatchTelemetry.MeterName)` (D131). The `process` span of `ProcessAsync` is a child of the current span, for example the span of an HTTP request. Each `send` span starts a new trace, with a link to the trace context of its outgoing message (D132).

The `process` span of the inbox processor follows `InboxTrace` of `TelemetryOptions` (D452, D453):
- `Link`, the default, starts a new trace with a link to the trace context that `AcceptAsync` stored. The messaging semantic conventions recommend this mode.
- `Parent` makes the span of the first try of a message a child of the stored trace context, with a link to that context, and a link to the current span of the loop when it has one. So a backend that builds a trace only from the parent ids, for example Seq, shows the request and the inbox stage in one trace. A retry starts a new trace with a link, as in the link mode, so the hours of the retries do not stretch the trace of the request.

[//]: # (snippet: telemetry)
```csharp
services.AddMsgHatch()
    .UseInMemoryStores()
    .ConfigureTelemetry(o => o.InboxTrace = InboxTraceMode.Parent);
```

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

The parent mode has these trade-offs:
- The sampling decision of the caller also applies to the inbox stage. A stored context with the flag "not sampled" gives a span that the OpenTelemetry SDK does not record, and the outgoing messages carry the id of that span with the same flag.
- A retry is a trace of its own, so the first try and a retry of the same message look different.
- A tail sampler that waits a fixed time for the spans of a trace can decide before a late `process` span arrives, for example after a long wait in the inbox.

When the inbox processor starts no span, because no listener samples it, each outgoing message gets the stored trace context of its received message (D455). So a later send links to the trace of the caller, also in a process with no listener on the source `MsgHatch`.

The inbox loop and the outbox loop of each channel begin the logger scope `LinkedTraceId` for each claimed message with a stored trace context (D454). Its value is the trace id of that context, as 32 lowercase hexadecimal characters: the trace of the request for the inbox stage of an `AcceptAsync`, and the trace of the `process` span for a send. Each log record of the work of the message gets it: the events of MsgHatch, of the channel packages, of the router, and of the template engines, and the records of host code and of the libraries that the work calls. So the Seq query `@TraceId = 'A' or LinkedTraceId = 'A'` finds the logs of the trace `A` and of the stage after it. With the parent mode, the sends of the first try of an inbox message are also in the result. A message with no stored context begins no scope.

A provider writes the property only when it writes scopes:
- The OpenTelemetry logging provider needs `IncludeScopes = true`, in `AddOpenTelemetry` of the logging builder or in the section `Logging:OpenTelemetry`. Its OTLP exporter then writes the property as an attribute of the log record.
- `Serilog.Extensions.Logging` adds the property to each event with no setting.
- The console provider needs `IncludeScopes = true`, for example in `AddSimpleConsole`, and then writes `LinkedTraceId:{id}`.

A scope allocates 152 B for each message in the dispatch benchmark, which has a provider that takes the scopes and writes no record. With the OpenTelemetry provider, a scope allocated 208 B, and with no logger nothing. The scope makes the text of the trace id only when a provider reads it.

## Stop of the host

The host starts `RunAsync` of each dispatcher from its own `BackgroundService`. At `SIGTERM`, for example from `docker stop` or from Kubernetes, the .NET host cancels the token of the loops. It then waits for each hosted service for up to `HostOptions.ShutdownTimeout`, 30 seconds by default, and disposes the services.

At the stop, each loop releases at once each claimed message that no worker started, so a loop of another process can claim it (D458, D464). At the same time, the loops record the result of each finished send or pipeline. The records and the release have 5 seconds (D383). The container runtime sends `SIGKILL` when its grace period ends. After `SIGKILL`, no record, no release, and no `Dispose` runs. A claimed message then waits for the end of its lease, and a finished send with no record goes again after the lease.

Give the container a grace period that is longer than the stop of the host (D463):

- Make the grace period longer than `ShutdownTimeout`, plus the time of the `Dispose` calls, plus the time of a `preStop` hook of Kubernetes.
- Docker and Docker Compose wait only 10 seconds by default. Kubernetes waits 30 seconds, and this time includes the `preStop` hook. Both are too short for the default `ShutdownTimeout` of 30 seconds.
- Set `ShutdownTimeout` to 20 seconds with `services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(20))`. Set a grace period of 30 seconds: `stop_grace_period: 30s` in a Compose file, `docker stop --time 30`, or `terminationGracePeriodSeconds: 30` in the pod spec, which is the default of Kubernetes. A stop that ends sooner does not wait for the grace period.
- If the platform does not let you change the grace period, set a shorter `ShutdownTimeout`. Make it shorter than the grace period less the time of the `Dispose` calls, and longer than 5 seconds.
- Set the connect timeout of the connection string of each store, for example `Timeout` of Npgsql. A call that ignores its token waits for a store that does not answer until this timeout.
- Start the host with the exec form, for example `ENTRYPOINT ["dotnet", "App.dll"]`. With the shell form, the shell is process 1. It does not pass `SIGTERM` on, so the host gets only `SIGKILL`.

The grace period of 30 seconds leaves 10 seconds for the `Dispose` calls. When their servers do not answer, the SMTP pool takes at most 2 seconds of them (D466), and the PostgreSQL signal at most 5 seconds (D461, D467). The other dispatch signals write their waiting notifications for at most 2 seconds (D467).

## Extension points

A host or a package replaces a part of MsgHatch through one interface and its setup method. The store, channel, and signal packages call these setup methods in their own `Use...` methods.

| Interface | Part | Setup method |
|---|---|---|
| `IMessageRouter<TEvent>` | The routes of one event. | `WithRouter`, or `UseRouter` with an `IOpenRouterFactory` for each message type with no router of its own |
| `IPayloadLoader<TEvent, TPayload>` | The payload of the channels. | `WithPayload` or `UsePayloadLoader` |
| `IEnvelopeComposer<TEvent, TEnvelope>` | The envelope of one channel. | `AsChannel`, which a channel package calls |
| `ITransport` | The send of the outgoing messages of one channel. | `UseTransport` |
| `IInboxStore`, `IOutboxStore` | The messages of one tenant: add, read, count, retry, and cancel. | `UseInboxStore`, `UseOutboxStore` |
| `IInboxDispatchStore`, `IOutboxDispatchStore` | The claims, the results, and the release at a stop (D457) of the dispatch loops, for all tenants. | `UseInboxDispatchStore`, `UseOutboxDispatchStore` |
| `IRegistrySettingsStore` | The stored settings of the channels and the message types. | `UseRegistrySettingsStore` |
| `ITenantRegistryStore` | The tenants of the tenant registry. | `UseTenantRegistryStore` |
| `ITenantCacheBackend` | The cache of the stored tenants. | `UseTenantCache`, which `UseHybridTenantCache` and `UseFusionTenantCache` call |
| `IDispatchSignal` | The wake-up of the dispatch loops in other processes. | `UseDispatchSignal` |
| `ITenantSource` | The tenants of a storage for each tenant, and the known tenants of the management routes. | `UseTenantSource` |
| `IExceptionClassifier<TClient>` | The mapping of an exception of a library that the client package does not reference. | `AddExceptionClassifier` |
| `ITrafficQueries` | The scopes and the closed seconds of the live traffic. | `UseTrafficQueries`, for example the client of a traffic hub |
| `ITrafficScopeResolver` | The company of the target of a try, for the seconds of a company. | `UseSubscriptions`, or a `Replace` of the singleton after the setup calls |

Each store and each transport returns an `Error` for a failure, and does not throw. A second selection of a store or of the dispatch signal gives a setup error at the start of the host.

## Options

[//]: # (options: MsgHatchOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `DefaultLanguage` | `string` | `en` | Required. A culture that .NET knows. The language when no other rule gives one. |
| `EnableLogging` | `bool` | `true` | Adds or removes all logging wrappers. |
| `Roles` | `MsgHatchRoles` | `Consumer, Publisher` | The roles of the host. |

The dispatch loops of the inbox and the outbox have the named options `Inbox` and `Outbox` in the section `Dispatch` under the root, by default `MsgHatch:Dispatch`:

[//]: # (options: DispatchOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `MaxDegreeOfParallelism` | `int` | `8` | 1 to 256. The send workers of each dispatch loop. |
| `QueueCapacity` | `int` | `16` | 1 to 4096, and at least `MaxDegreeOfParallelism`. |
| `Lease` | `TimeSpan` | `00:01:00` | 5 seconds to 1 hour. The lease of a claimed message. A stop releases each claimed message that no worker started, so that message does not wait for the end of its lease (D458). |
| `LeaseSafetyMargin` | `TimeSpan` | `00:00:10` | 0 to 30 minutes, and less than `Lease`. A worker skips a message whose lease ends within this time. |
| `PollInterval` | `TimeSpan` | `00:00:01` | 10 milliseconds to 10 minutes. The first poll delay after an empty claim. |
| `MaxPollInterval` | `TimeSpan` | `00:00:30` | 10 milliseconds to 1 hour, and not less than `PollInterval`. |
| `EnablePolling` | `bool` | `true` | Set it to false only where a signal reaches each loop, for example in one process. |

The retries have the named options `Inbox`, a channel name, or the content type of one registration in the section `Retry` under the root, by default `MsgHatch:Retry`:

[//]: # (options: RetryOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `MaxTryCount` | `int` | `8` | 1 to 100. The maximum number of tries of one message. |
| `BaseDelay` | `TimeSpan` | `00:00:05` | 1 millisecond to 1 hour. The delay after the first failed try. |
| `MaxDelay` | `TimeSpan` | `00:15:00` | 1 second to 7 days, and not less than `BaseDelay`. |
| `Expiry` | `TimeSpan?` | none | 1 second to 30 days. The time after the accept of the event after which a message is not sent. Not for `Inbox`. |

The automatic down state of a channel has the named options of the channel name in the section `ChannelDown` under the root, by default `MsgHatch:ChannelDown`:

[//]: # (options: ChannelDownOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `ErrorThreshold` | `int` | `5` | 1 to 1000. The transient errors in a row after which a dispatch loop marks the channel down. |
| `CheckInterval` | `TimeSpan` | `00:00:30` | 1 second to 1 hour. The time between two health checks of a down channel. |

A test message, with `MessageFlags.Test`, follows the named options of the channel name in the section `TestDelivery` under the root, by default `MsgHatch:TestDelivery`:

[//]: # (options: TestDeliveryOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Mode` | `TestDeliveryMode` | `Suppress` | How the channel handles a test message. |
| `RedirectTo` | `string?` | none | At most 256 characters. The test address or group of the mode `Redirect`, which needs it. |

The stored registry, of `UseStoredRegistry`, reads its settings again after an interval. Its section is `Registry` under the root, by default `MsgHatch:Registry`:

[//]: # (options: RegistryOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `RefreshInterval` | `TimeSpan` | `00:00:30` | 1 second to 1 hour. A write of another process is visible after it. |

The traffic monitoring of `UseTrafficMonitoring` keeps its closed seconds for an interval. Its section is `Traffic` under the root, by default `MsgHatch:Traffic`:

[//]: # (options: TrafficOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `HistorySeconds` | `int` | `600` | 60 to 3600. The closed seconds that the monitor keeps for each tenant. |

The tenant cache of `UseStoredTenants` and `UseTenantCache` (D412). Its section is `TenantCache` under the root, by default `MsgHatch:TenantCache`:

[//]: # (options: TenantCacheOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Expiration` | `TimeSpan` | `00:00:30` | 1 second to 1 hour. A change in another process with no shared cache counts after it. |
| `KeyPrefix` | `string` | `msghatch:tenants` | Letters, digits, `:`, `_`, and `-` only. The start of the cache key. |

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

The traces of the inbox stage have the section `Telemetry` under the root, by default `MsgHatch:Telemetry` (D453). `ConfigureTelemetry` changes them in code, and a value from code wins:

[//]: # (options: TelemetryOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `InboxTrace` | `InboxTraceMode` | `Link` | `Link` or `Parent` (D452). A value that the enum does not define fails. The trace of the `process` span of the inbox processor. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "DefaultLanguage": "en",
    "Dispatch": {
      "Outbox": {
        "MaxDegreeOfParallelism": 16,
        "PollInterval": "00:00:02"
      }
    },
    "Retry": {
      "Inbox": {
        "MaxTryCount": 10,
        "MaxDelay": "00:30:00"
      }
    },
    "Registry": {
      "RefreshInterval": "00:01:00"
    }
  }
}
```

The sections of a channel under the root, for example `Retry:Email`, `ChannelDown:Email`, and `TestDelivery:Email`, by default `MsgHatch:Retry:Email`, `MsgHatch:ChannelDown:Email`, and `MsgHatch:TestDelivery:Email`, bind for each message type that the host registers on that channel.

## Performance

The benchmarks of the repository give these figures for version 0.16.1. They ran with BenchmarkDotNet 0.15.8 on .NET 10.0.15 in Release, on an AMD Ryzen AI 7 350 with 8 cores and Windows 11. Each router, composer, store, and transport of a benchmark gives a result that it made before the measurement. So the figures show only the cost of MsgHatch, and a real store or transport adds its own time and bytes. The allocated bytes include the bytes of all threads.

| Operation | Mean time | Per second | Allocated |
|---|---|---|---|
| `INotificationService.ProcessAsync` of one event with 1 route, on the in-memory stores | 1.09 µs | 920,000 | 688 B |
| `ProcessAsync` of one event with 100 routes | 25.6 µs | 39,000 | 30,793 B |
| `ProcessAsync` of one event with 10,000 routes | 4,520 µs | 220 | 3,004,556 B |
| One send of `IOutboxDispatcher.DispatchPendingAsync`, in a batch of 100 messages | 0.21 µs | 4,800,000 | 115 B |
| One send of `DispatchPendingAsync`, with a transport that ends asynchronously | 0.29 µs | 3,400,000 | 303 B |
| One send of `IOutboxDispatcher.RunAsync`, in a batch of 100 messages that a signal wakes | 0.90 µs | 1,100,000 | 214 B |
| One claim of the in-memory outbox, next to 10,000 finished messages | 0.19 µs | 5,300,000 | 936 B |
| One store call through the logging wrapper, with the Debug level off | 0.05 µs | 20,000,000 | 0 B |
| One count of the traffic monitoring | 0.03 µs | 33,000,000 | 0 B |
| `DeterministicId.Create` | 0.25 µs | 4,000,000 | 0 B |

The column "Per second" is 1 divided by the mean time, rounded to two significant digits. It is the number of operations in one second. Each operation runs on one thread, except a send, which runs on the up to 8 workers of the default `MaxDegreeOfParallelism`. The figure includes no real store and no real transport. A host with a real store and a real transport gets fewer operations in one second.

Each further route of an event allocates about 300 B. The bytes of one send are the publish try, and a share of the claim of its batch.

The traffic monitor keeps about 53 B for a closed second of a tenant with no traffic in that second. It keeps about 453 B for a busy second with 2 received rows and 6 outgoing rows. So with the default `HistorySeconds` of 600, a busy tenant keeps about 270 KB. A tenant with no traffic in its kept seconds and no watcher keeps no memory.

## Version history

### 0.24.2 (2026-12-05)

- A failed notify after a resume of a channel or a retry of messages gives the Warning event 1805, and a failed notify after a channel check that marks a channel up gives the Warning event 1409. The command or the check keeps its result (D469). Before, an error of the notify was dropped with no log, and an exception failed the command after the store held the change, or skipped the event 1403 of a provider check.

### 0.24.1 (2026-12-05)

- At a stop, the dispatch loops release the claimed messages that no worker started at once, while the running pipelines and sends end (D464). Before, the release waited for each running pipeline and send and for their records, so a slow send or store could use up the 5 seconds of D383 before the release. A message that a worker reads after the stop goes into a second release after the workers end. `ProcessPendingAsync` and `DispatchPendingAsync` release the positions of their batch that did not start at the cancel at once.
- The tenant dispatch stores of `UseStorageForEachTenant` release in the store of each tenant at the same time, so a store that answers slowly does not hold the others. An exception of one store becomes `Errors.Exception`, and the other stores still release their messages. A claim whose tenant claim is cancelled at the stop keeps the messages that it claimed before, so the loop releases them (D465).
- An exception of the notify after a release no longer leaves `RunAsync`. An exception or an error of this notify gives the new Warning event 1408 with the topic and the error.
- The new section "Stop of the host" gives the grace period of the container: a `ShutdownTimeout` of 20 seconds and a grace period of 30 seconds (D463).

### 0.24.0 (2026-12-05)

- Breaking: `IInboxDispatchStore` and `IOutboxDispatchStore` get `ValueTask<ErrorOr<int>> ReleaseAsync(IReadOnlyList<T> messages, DateTime nowUtc, CancellationToken ct)` with no default implementation (D457, D459), so a dispatch store of the host implements it. The store releases each given message whose stored lease end equals the lease end of the given message: it sets `NextTryAtUtc` to `nowUtc`, ends the lease, and adds no try. It gives the number of the released messages.
- At a stop, the dispatch loops release the claimed messages that no worker started, so these messages do not wait for the end of their lease. `ProcessPendingAsync` and `DispatchPendingAsync` release the messages of their batch that did not start before the cancel. A release of one message or more notifies the topic of the loop. The loop logs the Information event 1406 with both counts, or the Warning event 1407 for a store error or an exception (D458).
- The new method `DeliveryState.ReleasedAt(DateTime? claimedLeaseUntilUtc, DateTime nowUtc)` gives the released state, or null when the message has no lease end or the two lease ends differ (D457).

### 0.23.0 (2026-12-05)

- `TelemetryOptions` has `InboxTrace` of the new enum `InboxTraceMode`, in the section `Telemetry` under the root, and `ConfigureTelemetry` changes it in code (D453). The mode `Parent` makes the `process` span of the first try of an inbox message a child of its stored trace context, with a link to it and to the ambient span (D452). The default `Link` keeps the new trace with a link.
- An inbox message with no `process` span gives its stored trace context to its outgoing messages, in place of the id of the current activity of the loop (D455).
- The inbox loop and the outbox loop of each channel begin the logger scope `LinkedTraceId` for each message with a stored trace context, so each log record of the work of the message has the trace id of the stage before it (D454).

### 0.22.0 (2026-12-05)

- Breaking: `IInboxDispatchStore` and `IOutboxDispatchStore` get `ValueTask<Error?> CheckHealthAsync(CancellationToken ct)`, so a host with its own dispatch store implements it (D439, D441).
- The health checks of `Microsoft.Extensions.Diagnostics.HealthChecks`: `WithDispatchHealthCheck`, `WithInboxStoreHealthCheck`, `WithOutboxStoreHealthCheck`, `WithOutboxBacklogHealthCheck`, and `WithChannelHealthCheck`, with the options classes `DispatchCheckOptions`, `StoreCheckOptions`, `BacklogCheckOptions`, and `ChannelCheckOptions` (D430 to D436).
- A channel check checks the provider of an idle channel in the background when its last answer is older than `ProviderCheckAfter` (D437).
- The events 1505 and 1506 record a failed health check of the store of a tenant and its recovery, with the tenant id. The package depends on `Microsoft.Extensions.Diagnostics.HealthChecks` (D438).

### 0.18.0 (2026-12-04)

- `PublishReceipt` and `PublishTry` have the init property `ProviderResponse`: the text of the reply of the provider for a success, with no status code, or null (D409). Their constructors and their deconstruction do not change. The dispatch copies the response from the receipt to the try, and `MsgHatchJson.DeserializeTries` reads a try with no `providerResponse` as null.
- `Errors` has two new transient types (D440): `Unauthenticated` (401), when a provider refuses the credentials of a channel, and `CredentialsUnavailable` (424), when the credential source of a channel gives no credentials. `Errors.Find` knows both codes.

### 0.17.1 (2026-12-04)

- Breaking: `ITenantCacheBackend.TryGetAsync` and `SetAsync` are now `TryGetTenantListAsync` and `SetTenantListAsync`, so a later cache with one entry for each tenant can add members for one tenant.
- The log events hold the meaningless ids of their fact (D37). A send, a record of a try, and a dispatch exception of an outgoing message (1350, 1351, 1306, 1307, 1400) hold the received message `MessageId`, the `MessageType`, and the `UserId` or the `CompanyId` of a user target or a company target. A route that the pipeline skips or that fails (1012, 1013) holds the `UserId` or the `CompanyId` of its target. A failed notify of the dispatch signal (1010) holds the received message, its type, its tenant, and its flags. The add of the outbox (1300, 1301) holds the received message and the type of the first message.
- The management events of the inbox (1214, 1215), the outbox (1318, 1319), and the delivery (1800, 1801, 1803) hold the id of the call and each filter that names one thing: `OutgoingMessageId`, `MessageId`, `MessageType`, `Channel`, `UserId`, and `CompanyId`. A list of ids gives its id only when it has one id. A failed pause or resume (1801) holds the channel. A failed watch of the traffic (3402) holds the company.
- The event 1803 makes the text of its filters only when the logger writes the level Information. The pipeline resolves its logger one time for each scope, at its first record.

### 0.17.0 (2026-12-04)

- The tenant cache (D412): `UseStoredTenants` puts the tenant registry store behind a caching wrapper with the backend contract `ITenantCacheBackend`, a default backend in the process, `UseTenantCache` for another backend, `ITenantCache` for an invalidation after a change outside the library, and `TenantCacheOptions` in the section `TenantCache`.
- `ITenantRegistryStore` keeps the tenants of the whole system as `TenantEntry` values, with a save with the revision rule of D79 and a lookup of one tenant by its key (D391). `UseInMemoryStores` registers `InMemoryTenantRegistryStore`, and `UseTenantRegistryStore` registers a store of the host. The logging wrapper of the store logs the events 2919 to 2924, with the tenant id and the revision, and never the display name or the description. `TenantEntryRules` checks an entry with the lengths of the registry entries (D171).
- `ITenantQueries` and `ITenantCommands` manage the tenant registry (D394). `GetTenantsAsync(TenantQuery)` gives a `TenantPage` with `Limit`, by default 100 and at most 500, and the cursor `After`, the id of the last tenant of the page before. `GetTenantAsync`, `SaveTenantAsync` with the expected revision, and `DeleteTenantAsync` act on one tenant. `AddMsgHatch` registers the in-process implementation, which runs `TenantEntryRules` first, and gives `NotFound` with no tenant registry store. The tenants belong to the whole system, so a command of a tenant key gives `Rejected`. `UseTenantQueries` and `UseTenantCommands` select another implementation, for example an HTTP client. The logging wrappers log the events 2925 to 2930. A delete removes the entry only: the messages, the subscriptions, and the templates of the tenant stay (D395).
- `UseStoredTenants()` selects the tenant registry as the tenant source (D391). Its list has the ordinal order of the ids, and its `ContainsAsync` searches the cached list (D412). A host with `UseStoredTenants` and no tenant registry store fails at the start.
- `UseConfiguredTenants()` selects the tenants of the configuration as the tenant source (D392). `ConfiguredTenantOptions` binds the list `Ids` from the section `Tenants` under the root, by default `MsgHatch:Tenants`. The validation refuses an id that `TenantId.Create` refuses, and an id that is in the list two times. The source gives the ids in the order of the configuration, and reads a change of the configuration with no restart.
- `UseTenantSource<TTenantSource>()` and its factory overload select the tenant source of the host apart from the storage, with its logging wrapper (D393). A second selection of a tenant source gives a setup error with the names of both setup methods. `UseStorageForEachTenant` has an overload with no tenant source, which takes the selected source, and the startup validation fails when no setup method selects one. The overloads with a tenant source stay.

### 0.16.1 (2026-12-03)

- The in-memory outbox keeps the pending messages of each channel in an index in the claim order of D144, so a claim reads only the due messages of its channel (A-17). A claim next to 10,000 finished messages takes about 0.2 µs, and no longer about 93 µs.
- The outbox records the try of a finished send with its own token, which cancels 5 seconds after the stop token of `RunAsync` or `DispatchPendingAsync` (D383, A-6). Before, a stop of the host also cancelled this record, so the message went again after its lease. The inbox completes or fails a received message after a finished pipeline with the same kind of token.
- An `Errors.OperationCancelled` of a send counts as a stop of the host only when the stop token is cancelled (D383, A-5). Otherwise the send gives a transient try. Before, a transport that gave `OperationCancelled` for its own time limit sent its message again with no try and no end.
- A send ends at the end of the lease of its message minus `LeaseSafetyMargin`, and at most `Lease` after its start, and gives a transient try with `Errors.Unavailable` (A-2). So a send that does not end, for example to a slow SignalR client, holds a worker only until then. The sends of one claim share one timer.
- A transient error of a route, for example `Errors.Unavailable` of a template store, makes the event fail with that error before the store of its outgoing messages, so the inbox tries the event again (A-7). Before, the pipeline stored the outgoing messages of the other routes, and the event did not come again. Each failed route logs the Warning event 1013.
- `MsgHatchJson` gives `Errors.UnsupportedVersion` for a stored message with a content type, a trace type, or an enum value that this code does not know (A-8). So an older instance leaves the message to a newer one. Before, it gave `Errors.SerializationFailed`.
- A tenant store whose claim throws stops only the claim of that tenant: the claim logs the event 1502 for the tenant, and claims the other tenants (A-10). Before, the exception stopped the claim of each tenant.
- An exception of `IDispatchSignal.NotifyAsync` after the store of an event logs the Warning event 1010, and the event gives no error, because its outgoing messages are stored (D102, A-18). `IRegistryCommands.CheckChannelAsync` gives `Errors.Exception` for a health check that throws, and adds no row to the state history.
- The work methods of the inbox and the outbox take their state machines from a pool (A-11). With a transport that yields, a send of `DispatchPendingAsync` allocates 309 B, and 950 B before.
- The startup error of `DefaultLanguage` says that a host with `InvariantGlobalization` has no predefined culture, and the README says that MsgHatch needs the ICU culture data of .NET (B-14, G-15).
- The traffic monitor drops the history of a tenant with no traffic in its kept seconds and no watcher, so an idle tenant keeps no memory (B-2). Its next traffic adds it again, and `GetScopesAsync` gives it again.
- The service provider of a tenant service gives itself for `IServiceProvider` and `IKeyedServiceProvider`, so a tenant service that takes the provider gets the services of its own tenant key (B-4). Before, it got the root provider, with the services of `TenantKey.None`.
- The traffic counter adds no count when no take of the traffic monitor ran for 16 seconds, and logs the Warning event 3405 one time (B-5). So the counts do not grow in a host that does not run `ITrafficMonitor.RunAsync`. The next take starts the counts again.
- The first tick of the traffic monitor starts at the oldest second whose bucket holds counts, so a count from before the start of the monitor gets its own second (B-6). Before, such a count showed 16 seconds later in another second.
- The registry keeps a copy of the list `DisabledChannels` of a saved message type entry, so a later change of the list of the caller does not change the registry (B-11).

### 0.16.0 (2026-12-02)

- Breaking: `IInboxDispatchStore.CompleteAsync` and `FailAsync` change a received message only when its stored `LeaseUntilUtc` equals the one of the claimed message, and else give `Errors.Conflict` (D373). An inbox store of the host must make the same check. `InboxWork` reads a `Conflict` as a lost lease: it logs the Information event 1405, and counts no result. The logging wrapper of the store logs such a `Conflict` at the level Information. So a late result of a worker after its lease never sets a message of a second claim back to `Pending`.
- Breaking: `ChannelState.ChangeAsync` takes `CancellationToken ct`, and gives it to the read and the insert (D379).
- Breaking: `ChannelDownOptionsValidator`, `DispatchOptionsValidator`, `MsgHatchOptionsValidator`, `RegistryOptionsValidator`, `RetryOptionsValidator`, `TestDeliveryOptionsValidator`, `TrafficOptionsValidator`, `TenantInboxDispatchStore`, and `TenantOutboxDispatchStore` are internal, because only the setup methods build them (D380). The setup validates the options at the start, and selects the dispatch stores of each tenant, as before.
- Breaking: `INotificationService.AcceptAsync`, `ProcessAsync`, and `PreviewAsync` give `Errors.ValidationFailed` for a context with the message id `Guid.Empty` or the tenant `default(TenantId)`, and call no store and no router (D385).
- Breaking: A second `RunAsync` of one `IInboxProcessor` or `IOutboxDispatcher`, while the first one runs, throws `InvalidOperationException` (D385).
- Breaking: `UserId`, `CompanyId`, and `TenantId` refuse a text that is not valid UTF-16, for example an unpaired surrogate (D385).
- Breaking: Each command of `IRegistryCommands` of a tenant key gives `Errors.ValidationFailed` of `DeliveryRules.CheckGlobalAction`, because the registry belongs to the whole system (D385).
- Breaking: `DeliveryRules` refuses a time of the kind `DateTimeKind.Local`, and a filter `Type` or `Channel` that is the default of its id type. `DeliveryRules.CheckPurge` takes the finish time between the tenant key and the maximum count, and refuses a finish time of the kind `DateTimeKind.Local` (D385).
- Breaking: `RegistryEntryRules` refuses an entry whose channel, message type, or disabled channel is the default of its id type (D385).
- Breaking: A name of `ChannelId` or `MessageType`, and the name of a content type or a trace type, has at most 127 characters. `ChannelId.Create` and `MessageType.Create` check a name from outside, and give `Errors.ValidationFailed` for an invalid name, as `UserId.Create` does (B-8, D385).
- Breaking: a watch of `ITrafficQueries` adds no tenant and no company to `GetScopesAsync`, and keeps no history for a tenant with no traffic. Only the traffic adds them (D385).
- Breaking: `MessageFlags` has the underlying type `long`, so it has 64 bits for flags (D375). The stores keep the flags as a signed 64-bit integer, and find a test message by its bit, so a new flag needs no migration of a store. `MsgHatchJson` writes the names of the flags, and reads the names or a number.
- In a host with no outbox store, for example with `Roles.None`, each call of the in-process `IDeliveryQueries`, `IDeliveryCommands`, `IRegistryQueries`, and `IRegistryCommands` gives `Errors.NotFound`, which names `UseDeliveryApiClient` or `UseRegistryApiClient`. Before, the resolve threw `InvalidOperationException` (D385).
- The records with a list, for example `MessagePage<T>`, `ClaimResult<T>`, `RegistryEntries`, and `TrafficSecond`, compare the items of their lists and dictionaries in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, they compared the lists by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.15.0 (2026-12-02)

- An `Errors.Exception` from an exception of host code has the name of the exception type as its message, and keeps the exception in `Error.Exception` (D368). This applies to a router or a loader of the pipeline, a transport or an upgrade function that throws, and a claim that throws. So `LastError` of the inbox and `PublishTry.ErrorMessage` keep no text of the exception, for example no email address. The inbox logs the event 1401 with the exception, as the outbox logs the event 1400.
- `ITenantSource.ContainsAsync` tells whether the source has one tenant (D370). The management routes of the `.AspNetCore` packages call it for each request with the query value `tenantId`, and refuse a tenant that it does not find. Its default reads the whole list of `GetTenantsAsync`, so each source still compiles, and a source that reads a store overrides it with a lookup of one tenant. The logging wrapper forwards it, and logs the tenant id with the events 1503 and 1504.

### 0.13.0 (2026-12-02)

- Breaking: `DeliveryTargetKind` has the new member `Addresses` at the end (D352). It is the target of the fixed address lists of the channel settings, and its id names the lists. A switch on the kind needs one more case. `DeterministicId` writes the byte `l` for it, so an address target and a company target with the same id give different ids.
- `IAddressListSettings` with the nullable lists `To`, `Cc`, and `Bcc` (D351). A router reads the address lists of the channel settings through it, with no reference to the channel package.
- The default `ITrafficScopeResolver` of `UseTrafficMonitoring` gives no company for an address target, because a router of the host can give it another id.
- `PayloadBuilder.AsChannel` with a composer factory, as `MessageBuilder.AsChannel` has. A channel package gives its composer the named options of the content type with it, for example the sender options of an email registration.

### 0.12.0 (2026-12-01)

- A claim round of a dispatch loop that throws, for example in the health check of a transport of the host, no longer stops the loop. The loop logs the event 1404 at the level Error, waits the poll delay, and claims again. The work queue completes at each end of the claim loop, so its workers end with it.

### 0.11.0 (2026-12-01)

- The traffic monitoring (D343 to D345): `UseTrafficMonitoring` with `TrafficOptions.HistorySeconds`, the traffic wrappers of the dispatch stores, `ITrafficMonitor`, `ITrafficQueries` with `UseTrafficQueries`, `ITrafficScopeResolver`, and `TrafficRules`. `AddMsgHatch` registers the in-process `ITrafficQueries`, which gives `ValidationFailed` with no traffic monitoring.

### 0.9.0 (2026-11-26)

- Breaking: `MsgHatchBuilder.UseInboxStore` with a factory has the optional parameter `lifetime`, by default `ServiceLifetime.Singleton`. A caller compiled against 0.8.0 must compile again, and its source does not change. A storage package selects a scoped inbox tenant store with it, for example the inbox in the transaction of the host of `MsgHatch.Data.EFCore` (D332). The other stores stay singletons.

### 0.8.0 (2026-11-26)

- Breaking: the constant `SectionName` is removed from each options class. `MsgHatchOptions.DefaultSectionKey` is the default root, `MsgHatch`, and each other options class has the constant `SectionKey`, the key of its section under the root, for example `RetryOptions.SectionKey`. The default paths do not change.
- `AddMsgHatch` has the parameter `configSectionPath`, the root of all configuration sections of MsgHatch, for example `App:Messaging`. The sections of the core and of the other MsgHatch packages follow the root. `MsgHatchBuilder` has `ConfigSectionPath` and `SectionPathOf`. The first call of `AddMsgHatch` sets the root, and a later call with another root fails the startup validation.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable versions of the `Microsoft.Extensions` packages within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.2.0 (2026-11-23)

- The delivery target kind `Tenant`: a target for all users of the tenant of the message, with an empty target id. A router of the host can return it, for example for a SignalR message to a whole tenant. The deterministic id of a tenant target differs from the id of a user target and of a company target.

### 0.1.2 (2026-11-23)

- Fix: a second call of `AddMsgHatch` bound the section `MsgHatch` again, so a value of the configuration replaced a value from code of an earlier call. Now only the first call binds the options, and a value from code wins in each order of the calls.

### 0.1.0 (2026-11-22)

- The first version: the DI builder, the message registration, the inbox processor and the outbox dispatcher, the stores and the in-memory stores, the registries, the dispatch signal in one process, a storage for each tenant, the delivery and registry APIs, and the telemetry.
