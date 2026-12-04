# MsgHatch.AspNetCore

The ASP.NET Core HTTP endpoints of the delivery management API and of the registry administration of [MsgHatch](https://github.com/biliktamas79/MsgHatch), and the SignalR hub of its live traffic. The endpoints call `IDeliveryQueries`, `IDeliveryCommands`, `IRegistryQueries`, and `IRegistryCommands` of `MsgHatch.Domain`, and the hub calls `ITrafficQueries`.

The delivery endpoints can retry, cancel, and pause for the whole outbox, and the error texts of a provider can contain an address. Protect each group with an authorization policy, and the content group with a stricter one.

## Install

```shell
dotnet add package MsgHatch.AspNetCore
```

## Setup

The host registers MsgHatch with `AddMsgHatch` of `MsgHatch.Domain`, and then maps the four route groups:

[//]: # (snippet: setup)
```csharp
app.MapMsgHatchDelivery()
    .RequireAuthorization("DeliveryAdmin");
app.MapMsgHatchDeliveryContent()
    .RequireAuthorization("DeliveryContent");
app.MapMsgHatchRegistry()
    .RequireAuthorization("RegistryAdmin");
app.MapMsgHatchTenants()
    .RequireAuthorization("TenantRegistryAdmin");
```

`MapMsgHatchDelivery` maps the overview: the traffic, the lists of the inbox and the outbox, the retry, the cancel, the purge, and the pause and the resume of a channel. `MapMsgHatchDeliveryContent` maps the content of a message. Both groups have the default prefix `/delivery`, and a host maps both with the same prefix. `MapMsgHatchRegistry` maps the channels and the message types under `/registry`. `MapMsgHatchTenants` maps the list, the read, the save, and the delete of the tenants of the tenant registry under `/tenants` (D394). Its routes act on the list of all tenants, so they take no `tenantId` and ask no `CanAccess`, and the policy of the group decides. A route reads the tenant id of the path from the raw request target, unescaped one time, so an id with `/` or `%` round-trips. The HTTP client of `MsgHatch.Api.Client` calls the same routes.

## Tenants

A delivery route uses the data of the tenant of the query value `tenantId` only when the host allows it (D369). `MapMsgHatchDelivery` and `MapMsgHatchDeliveryContent` take options with `CanAccess`, a function of the caller, the tenant or null, and a cancellation token:

[//]: # (snippet: tenants)
```csharp
app.MapMsgHatchDelivery(configure: o => o.CanAccess = (caller, tenant, ct) =>
        ValueTask.FromResult(tenant is not { } id || caller.HasClaim("tenant", id.Value)))
    .RequireAuthorization("DeliveryAdmin");
```

With no `CanAccess`, a request with `tenantId` gives 403 `Rejected`, and a request with no `tenantId` runs as before, so a host with no tenants needs no setup. With `CanAccess`, each request asks it, also a request with no tenant, which gives null. A refusal gives 403 `Rejected`, and a `tenantId` that is not valid, or a second `tenantId`, gives 400 before the function. Each group asks only its own `CanAccess`, so the content group needs its own function. When the host registers `ITenantSource`, a `tenantId` that its `ContainsAsync` does not find gives 404 `NotFound` before the route resolves a service, so an unknown tenant makes no service and no file. The pause, resume, purge, and test data routes act on all tenants, so they ask nothing. The options are code only, with no configuration section:

[//]: # (options: DeliveryEndpointOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `CanAccess` | `Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>?` | none | Gives true when the caller may use the data of the tenant, or of no tenant for null. With no function, a `tenantId` gives 403. |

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

The host calls `services.AddSignalR()`. The hub has the default path `/hubs/traffic`. `CanWatch` takes the token of the call, and the hub awaits it, so a rule can read a database (D378). `GetScopes` gives the tenants and the companies that `CanWatch` allows, and the streaming method `Watch(tenant, company)` gives the kept seconds of the scope first, and then each closed second. With no `CanWatch`, each watch fails with `Rejected`, and `GetScopes` gives no scope. An id that is not valid gives `ValidationFailed`. A connection has at most 10 watches at a time, and the next watch gives `Rejected`. An error is a `HubException` with the name of its error type. The hub reads its rules from the services, so it also works with Azure SignalR Service. The client of `MsgHatch.Api.Client` watches the hub.

A host with no reflection, for example a Native AOT host, puts `TrafficHubJson.Default` of `MsgHatch.Api.Contracts` first in the `PayloadSerializerOptions` of the JSON protocol of SignalR:

[//]: # (snippet: traffic-aot)
```csharp
builder.Services.AddSignalR().AddJsonProtocol(static json => json.PayloadSerializerOptions.TypeInfoResolverChain.Insert(0, TrafficHubJson.Default));
```

The hub then writes the outcome of a try as a string, for example `"Succeeded"`. The client of `MsgHatch.Api.Client` reads the outcome as a string and as a number.

## Version history

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` and `EnableRequestDelegateGenerator` (D399), as `MsgHatch.Subscriptions.AspNetCore` and `MsgHatch.Templates.AspNetCore` do. So the request delegate generator writes the code of each endpoint of `MapMsgHatchDelivery`, `MapMsgHatchDeliveryContent`, `MapMsgHatchRegistry`, and `MapMsgHatchTenants` at build time, and a host can publish the package trimmed or with native AOT. The routes, the status codes, and the bodies do not change. The README shows the JSON setup of the traffic hub for a host with no reflection.

### 0.18.0 (2026-12-04)

- An error of the new types `Errors.Unauthenticated` and `Errors.CredentialsUnavailable` of `MsgHatch.Domain` gives the status 503 with its `errorType` (D440). A 401 tells a client that the server refused its own token, so the credential errors of a channel never give 401.

### 0.17.0 (2026-12-04)

- `MapMsgHatchTenants(prefix = "/tenants")` maps `GET {prefix}` with `limit` and `after`, and `GET`, `PUT`, and `DELETE {prefix}/{tenant}`, on `ITenantQueries` and `ITenantCommands` of `TenantKey.None` (D394). The routes take no `tenantId` and ask no `CanAccess`. The errors are problem details with `errorType`, as in the other routes. A route reads the tenant id from the raw request target of Kestrel, because the server keeps an escaped `/` of a route value as `%2F`.
- With `UseStoredTenants` or `UseConfiguredTenants` of `MsgHatch.Domain`, the check of D370 of the management routes asks the selected tenant source.

### 0.16.1 (2026-12-03)

- A request body with the content type `application/json` and a charset that .NET does not know, for example `charset=bogus`, gives 415 and calls no service (H-10). Before, it gave 500.

### 0.16.0 (2026-12-02)

- Breaking: `TrafficHubOptions.CanWatch` is `Func<ClaimsPrincipal, string?, string?, CancellationToken, ValueTask<bool>>`, and the hub awaits it, so a rule can read a database (D378).
- Breaking: the delivery routes read the query values `createdFromUtc`, `createdToUtc`, and `dueBeforeUtc`, and the body values `finishedBeforeUtc`, `createdFromUtc`, `createdToUtc`, and `dueBeforeUtc` (D379).
- Breaking: A query with two `tenantId` values gives 400 `ValidationFailed` before `CanAccess`. Version 0.15.0 read them as one text with a comma (D385).
- Breaking: `POST {prefix}/channels/{channel}/resume` requires the content type `application/json`, and else gives 415, as the routes with a body do (D385).
- Breaking: `MapMsgHatchTraffic` has no parameter `configure`. The host sets `TrafficHubOptions` in its services, for example with `services.Configure<TrafficHubOptions>(...)`, so the hub also reads them with Azure SignalR Service (D385).
- Breaking: a connection of the traffic hub has at most 10 watches at a time, and the next watch gives `Rejected` (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.15.0 (2026-12-02)

- Breaking: a delivery route with the query value `tenantId` gives 403 `Rejected` when the host gives no `CanAccess` (D369). `MapMsgHatchDelivery` and `MapMsgHatchDeliveryContent` take the last parameter `configure` with `DeliveryEndpointOptions.CanAccess`, a function of the caller, the tenant or null, and a cancellation token. Each group asks only its own function, and a request with no `tenantId` runs as before, so a host with no tenants changes nothing. With a function, each request asks it, also a request with no tenant, and a refusal gives 403. A `tenantId` that is not valid gives 400 before the function. The pause, resume, purge, and test data routes ask nothing.
- The problem details of a server error have one fixed `detail`: for `Unavailable`, `Exception`, and `SerializationFailed`, and for each error with an exception (D367). The message of such an error can have the text of an exception, for example a file path or a value of a key. Each other error keeps its message as the detail.
- When the host registers `ITenantSource`, a route asks its `ContainsAsync` for the query value `tenantId` before it resolves a keyed service (D370). A tenant that the source does not find gives 404 `NotFound`, so it makes no service and no file. An error of the source gives that error.

### 0.13.0 (2026-12-02)

- The delivery routes accept the target kind `Addresses` with a target id or with an empty one (D352).

### 0.11.0 (2026-12-01)

- The traffic hub (D346): `MapMsgHatchTraffic(pattern, configure)` maps a SignalR hub with `GetScopes` and the streaming method `Watch`, which streams the seconds of `ITrafficQueries` of `MsgHatch.Domain` 0.11.0. `TrafficHubOptions.CanWatch` holds the rules of the host, and with no rules each watch gives `Rejected`.

### 0.9.0 (2026-11-26)

- The package compiles only the half of the internal error mapping that gives the HTTP status of an error type, so it has no code that it does not call. The API and the behavior do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.0 (2026-11-23)

- The outbox filter of the query and of the bodies of a retry and a cancel accepts the target kind `Tenant` with no `targetId` or an empty one. A tenant target with a `targetId`, and each other target with no `targetId`, give 400.

### 0.1.0 (2026-11-22)

- The first version: the HTTP endpoints of the delivery management API with `MapMsgHatchDelivery` and `MapMsgHatchDeliveryContent`, and of the registry administration with `MapMsgHatchRegistry`.
