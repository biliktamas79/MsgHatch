# MsgHatch.Api.Client

The HTTP client of the registry API and of the delivery API of [MsgHatch](https://github.com/biliktamas79/MsgHatch), and the client of its traffic hub. The package implements `IRegistryQueries`, `IRegistryCommands`, `IDeliveryQueries`, and `IDeliveryCommands` of `MsgHatch.Domain` over HTTP, against the endpoints of `MsgHatch.AspNetCore` on another host, and `ITrafficQueries` over the SignalR traffic hub of that host. An admin UI host uses it with `MsgHatchRoles.None`.

The client runs the rules of each call first, so an input that breaks a rule gives the error of the rule with no HTTP call. A create is not idempotent, so a host does not add a retry handler.

## Install

```shell
dotnet add package MsgHatch.Api.Client
```

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch(o => o.Roles = MsgHatchRoles.None)
    .UseRegistryApiClient(configureHttp: http => http.AddHttpMessageHandler<TokenHandler>())
    .UseDeliveryApiClient(configureHttp: http => http.AddHttpMessageHandler<TokenHandler>());
```

Each interface has its own named HTTP client. The host adds its handlers with `configureHttp`, for example a handler that adds a token. Each setup method binds its options from its own section under the root of `AddMsgHatch`, by default `MsgHatch:RegistryApiClient` and `MsgHatch:DeliveryApiClient`, and a value from code wins. An overload takes the base address: `UseRegistryApiClient(new Uri("https://api.example.com/"))`.

`UseTenantApiClient` selects the client of `ITenantQueries` and `ITenantCommands` of the tenant routes of `MapMsgHatchTenants` (D394), with the options of the section `TenantApiClient`. Each call runs `TenantEntryRules` first, and a command of a tenant key gives `Rejected`, with no HTTP call.

## Traffic client

`UseTrafficApiClient` selects the client of the traffic hub of `MapMsgHatchTraffic` for `ITrafficQueries`, for example for the live traffic page of `MsgHatch.AdminUI`:

[//]: # (snippet: traffic)
```csharp
services.AddMsgHatch(o => o.Roles = MsgHatchRoles.None)
    .UseTrafficApiClient(o => o.AccessTokenProvider = tokens.GetTokenAsync);
```

The client sends the token of `AccessTokenProvider` in the header `Authorization` of each connection. `GetScopesAsync` uses a connection for one call, and each watch has its own connection. When the connection of a watch ends, the watch gives `Errors.Unavailable` one time, connects again after 1, 2, and 5 seconds and then each 10 seconds, and starts a new watch. It skips each second that it gave before, so the kept seconds of the server fill the gap. A refused watch gives `Errors.Rejected`, and a 401 or a 403 of the connection gives `Rejected` too. The parameter `configureConnection` changes the other options of each connection, for example a header or the transports. The client works with Native AOT, because it reads the hub with the JSON of `MsgHatch.Api.Contracts`.

The client is a service of the host, so all its connections use one identity: the token of `AccessTokenProvider`. So the live traffic page of an admin host shows each tenant and company that this token can watch, also to a user whose own role can watch less, for example a `TenantAdmin` of one tenant (D339). Give the traffic pages only to the users that may see each scope of the token, or give the host a token with only the scopes of its users (I-3).

## Options

[//]: # (options: RegistryApiClientOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `BaseAddress` | `Uri?` | none | Required. The absolute URI of the host of the API, with `https`, or with `http` only for a loopback address. |
| `Prefix` | `string` | `/registry` | Required. The prefix of `MapMsgHatchRegistry` on the host. |
| `Timeout` | `TimeSpan` | `00:00:30` | 1 second to 10 minutes. A request that is too slow gives `Errors.Unavailable`. |

[//]: # (options: TenantApiClientOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `BaseAddress` | `Uri?` | none | Required. The absolute URI of the host of the API, with `https`, or with `http` only for a loopback address. |
| `Prefix` | `string` | `/tenants` | Required. The prefix of `MapMsgHatchTenants` on the host. |
| `Timeout` | `TimeSpan` | `00:00:30` | 1 second to 10 minutes. A request that is too slow gives `Errors.Unavailable`. |

[//]: # (options: DeliveryApiClientOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `BaseAddress` | `Uri?` | none | Required. The absolute URI of the host of the API, with `https`, or with `http` only for a loopback address. |
| `Prefix` | `string` | `/delivery` | Required. The prefix of `MapMsgHatchDelivery` and `MapMsgHatchDeliveryContent` on the host. |
| `Timeout` | `TimeSpan` | `00:00:30` | 1 second to 10 minutes. A request that is too slow gives `Errors.Unavailable`. |

[//]: # (options: TrafficApiClientOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `BaseAddress` | `Uri?` | none | Required. The absolute URI of the host of the hub, with `https`, or with `http` only for a loopback address. |
| `HubPath` | `string` | `/hubs/traffic` | Required. The path of `MapMsgHatchTraffic` on the host. |
| `AccessTokenProvider` | `Func<Task<string?>>?` | none | Only from code. Gives the token of each connection, or null for no token. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "RegistryApiClient": {
      "BaseAddress": "https://api.example.com/"
    },
    "DeliveryApiClient": {
      "BaseAddress": "https://api.example.com/",
      "Timeout": "00:01:00"
    },
    "TrafficApiClient": {
      "BaseAddress": "https://api.example.com/"
    }
  }
}
```

## Version history

### 0.17.0 (2026-12-04)

- `UseTenantApiClient` and `TenantApiClientOptions`: the HTTP client of `ITenantQueries` and `ITenantCommands` of the tenant registry (D394), with the options of the section `TenantApiClient` under the root, by default `MsgHatch:TenantApiClient`. It escapes the tenant id of the path, runs `TenantEntryRules` first, and gives `Rejected` for a command of a tenant key, with no HTTP call.

### 0.16.1 (2026-12-03)

- A connection that ends during the read of a response body gives `Errors.Unavailable` (G-4). Before, the `IOException` came out of the client.
- The client of the traffic hub gives `Errors.SerializationFailed` when the hub gives the JSON null in place of the list of scopes or of a scope (H-17). Before, it gave a success with a null list.
- The delivery client and the registry client use the setup source of the template and the subscription clients (H-15). Their setup does not change.
- The section Traffic client says that all the connections of the client use the token of the host, so the token decides what each user of an admin host sees (I-3).
- Each await of the client uses `ConfigureAwait(false)`, also in the generated code, so a desktop app that blocks its UI thread on a call of the client does not deadlock (X-3).

### 0.16.0 (2026-12-02)

- Breaking: the delivery client sends the query values and the body values of a UTC time with the names of D379, so it needs the delivery routes of 0.16.0.
- Breaking: `DeliveryApiClientOptionsValidator`, `RegistryApiClientOptionsValidator`, and `TrafficApiClientOptionsValidator` are internal, because only the setup methods build them (D380). The setup validates the options at the start, as before.
- Breaking: The registry commands of a tenant key give the error of `DeliveryRules.CheckGlobalAction` with no HTTP call. The delivery and the registry clients run the new checks of `DeliveryRules` and `RegistryEntryRules` first (D385).
- The clients send the body `{}` with the content type `application/json` for each `POST` with no body, for example the resume of a channel (D385).
- Breaking: A `BaseAddress` with `http` fails the startup validation, except a loopback address, for example `http://localhost:5080/`, so a bearer token never goes as clear text over a network (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.11.0 (2026-12-01)

- The client of the traffic hub (D347): `UseTrafficApiClient` with `TrafficApiClientOptions` of the section `TrafficApiClient`, which implements `ITrafficQueries` of `MsgHatch.Domain` 0.11.0 over `Microsoft.AspNetCore.SignalR.Client`. A watch connects again after the end of its connection, and skips each second that it gave before. The package depends on `Microsoft.AspNetCore.SignalR.Client`.

### 0.9.0 (2026-11-26)

- The package compiles only the half of the internal error mapping that its generated HTTP calls use, so it has no code that it does not call. The API and the behavior do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constants `RegistryApiClientOptions.SectionName` and `DeliveryApiClientOptions.SectionName` are removed. `RegistryApiClientOptions.SectionKey` is `RegistryApiClient`, and `DeliveryApiClientOptions.SectionKey` is `DeliveryApiClient`, the keys of the sections under the root of `AddMsgHatch`, by default `MsgHatch:RegistryApiClient` and `MsgHatch:DeliveryApiClient`. The sections follow the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.Extensions.Http` within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the HTTP clients of the registry API with `UseRegistryApiClient` and of the delivery API with `UseDeliveryApiClient`.
