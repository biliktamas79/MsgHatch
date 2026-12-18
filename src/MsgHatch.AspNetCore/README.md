# MsgHatch.AspNetCore

The ASP.NET Core HTTP endpoints of the delivery management API and of the registry administration of [MsgHatch](https://github.com/biliktamas79/MsgHatch), and the SignalR hub of its live traffic. The endpoints call `IDeliveryQueries`, `IDeliveryCommands`, `IRegistryQueries`, and `IRegistryCommands` of `MsgHatch`, and the hub calls `ITrafficQueries`.

The delivery endpoints can retry, cancel, and pause for the whole outbox, and the error texts of a provider can contain an address. Protect each group with an authorization policy, and the content group with a stricter one.

## Install

```shell
dotnet add package MsgHatch.AspNetCore
```

## Quick start

The host registers MsgHatch with `AddMsgHatch` of `MsgHatch`, and then maps the five route groups:

[//]: # (snippet: setup)
```csharp
app.MapMsgHatchDelivery()
    .RequireAuthorization("DeliveryAdmin");
app.MapMsgHatchDeliveryContent()
    .RequireAuthorization("DeliveryContent");
app.MapMsgHatchDeliveryGlobal()
    .RequireAuthorization("DeliveryAdmin");
app.MapMsgHatchRegistry()
    .RequireAuthorization("RegistryAdmin");
app.MapMsgHatchTenants()
    .RequireAuthorization("TenantRegistryAdmin");
```

`MapMsgHatchDelivery` maps the overview: the channels, the traffic, the lists of the inbox and the outbox, the retry, and the cancel. `MapMsgHatchDeliveryContent` maps the content of a message, and the download of one attachment file of an outgoing message at `{prefix}/outbox/{id}/attachments/{position}`, with the content type and the file name of the email. `MapMsgHatchDeliveryGlobal` maps the 4 routes that act on all tenants: the pause and the resume of a channel, the purge, and the delete of the test data. A host that does not call it has no such route. The three groups have the default prefix `/delivery`, and a host maps them with the same prefix. `MapMsgHatchRegistry` maps the channels and the message types under `/registry`. `MapMsgHatchTenants` maps the list, the read, the save, and the delete of the tenants of the tenant registry under `/tenants`. Its routes act on the list of all tenants, so they take no `tenantId` and ask no `CanAccess`, and the policy of the group decides. A route reads the tenant id of the path from the raw request target, unescaped one time, so an id with `/` or `%` round-trips. The HTTP client of `MsgHatch.Api.Client` calls the same routes.

Each group requires authorization, also when the host does not call `RequireAuthorization`, so the default policy of the host applies. The policy that the host adds on the returned group also applies. A host with no authorization services serves no route of a group. A host that wants anonymous routes, for example a test host, calls `.AllowAnonymous()` on the returned group.

## Tenants

A delivery route uses the data of the tenant of the query value `tenantId` only when the host allows it. `MapMsgHatchDelivery`, `MapMsgHatchDeliveryContent`, and `MapMsgHatchDeliveryGlobal` take options with `CanAccess`, a function of the caller, the tenant or null, and a cancellation token:

[//]: # (snippet: tenants)
```csharp
app.MapMsgHatchDelivery(configure: o => o.CanAccess = (caller, tenant, ct) =>
        ValueTask.FromResult(tenant is not { } id || caller.HasClaim("tenant", id.Value)))
    .RequireAuthorization("DeliveryAdmin");
```

With no `CanAccess`, a request with `tenantId` gives 403 `Rejected`, and a request with no `tenantId` runs as before, so a host with no tenants needs no setup. With `CanAccess`, each request asks it, also a request with no tenant, which gives null. A refusal gives 403 `Rejected`, and a `tenantId` that is not valid, or a second `tenantId`, gives 400 before the function. Each group asks only its own `CanAccess`, so the content group needs its own function. When the host registers `ITenantSource`, a `tenantId` that its `ContainsAsync` does not find gives 404 `NotFound` before the route resolves a service, so an unknown tenant makes no service and no file. The pause, resume, purge, and test data routes of `MapMsgHatchDeliveryGlobal` act on all tenants, so a `tenantId` gives 400. Then each of them asks the `CanAccess` of its group with no tenant, and a refusal gives 403 `Rejected`, so a caller with access to one tenant cannot pause or purge for each tenant. With no function, they run, and the policy of the group decides. The options are code only, with no configuration section:

## Traffic hub

With the traffic monitoring of `UseTrafficMonitoring`, the host states in its services which caller may watch which tenant or company:

[//]: # (snippet: traffic-rules)
```csharp
builder.Services.Configure<TrafficHubOptions>(o => o.CanWatch = (caller, tenant, company, ct) => ValueTask.FromResult(caller.IsInRole("TrafficAdmin")));
```

Then it maps the traffic hub:

[//]: # (snippet: traffic)
```csharp
app.MapMsgHatchTraffic().RequireAuthorization();
```

The host calls `services.AddSignalR()`. The hub requires authorization, as each route group does, and `.AllowAnonymous()` on the returned builder opens it. The hub has the default path `/hubs/traffic`. `CanWatch` takes the token of the call, and the hub awaits it, so a rule can read a database. `GetScopes` gives the tenants and the companies that `CanWatch` allows, and the streaming method `Watch(tenant, company)` gives the kept seconds of the scope first, and then each closed second. With no `CanWatch`, each watch fails with `Rejected`, and `GetScopes` gives no scope. An id that is not valid gives `ValidationFailed`. A connection has at most 10 watches at a time, and the next watch gives `Rejected`. An error is a `HubException` with the name of its error type. The hub reads its rules from the services, so it also works with Azure SignalR Service. The client of `MsgHatch.Api.Client` watches the hub.

A host with no reflection, for example a Native AOT host, puts `TrafficHubJson.Default` of `MsgHatch.Api.Contracts` first in the `PayloadSerializerOptions` of the JSON protocol of SignalR:

[//]: # (snippet: traffic-aot)
```csharp
builder.Services.AddSignalR().AddJsonProtocol(static json => json.PayloadSerializerOptions.TypeInfoResolverChain.Insert(0, TrafficHubJson.Default));
```

The hub writes the body records of `MsgHatch.Api.Contracts`, and the outcome of a try as a string, for example `"Succeeded"`, also with the default JSON protocol. The client of `MsgHatch.Api.Client` reads the outcome only as a string, and reads an unknown outcome as the value -1.

## Options

The options of the delivery map methods are code only, with no configuration section. The snippet of the section Tenants sets `CanAccess`:

[//]: # (options: DeliveryEndpointOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `CanAccess` | `Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>?` | none | Gives true when the caller may use the data of the tenant, or of no tenant for null. With no function, a `tenantId` gives 403. |

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Api.Contracts](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Api.Contracts)
- [MsgHatch.Api.Client](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Api.Client)
- [MsgHatch.Subscriptions.AspNetCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.AspNetCore)
- [MsgHatch.Templates.AspNetCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.AspNetCore)
