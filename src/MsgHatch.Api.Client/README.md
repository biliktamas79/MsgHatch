# MsgHatch.Api.Client

The HTTP client of the registry API and of the delivery API of [MsgHatch](https://github.com/biliktamas79/MsgHatch), and the client of its traffic hub. The package implements `IRegistryQueries`, `IRegistryCommands`, `IDeliveryQueries`, and `IDeliveryCommands` of `MsgHatch` over HTTP, against the endpoints of `MsgHatch.AspNetCore` on another host, and `ITrafficQueries` over the SignalR traffic hub of that host. An admin UI host uses it with `MsgHatchRoles.None`.

The client runs the rules of each call first, so an input that breaks a rule gives the error of the rule with no HTTP call. A create is not idempotent, so a host does not add a retry handler.

## Install

```shell
dotnet add package MsgHatch.Api.Client
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch(o => o.Roles = MsgHatchRoles.None)
    .UseRegistryApiClient(configureHttp: http => http.AddHttpMessageHandler<TokenHandler>())
    .UseDeliveryApiClient(configureHttp: http => http.AddHttpMessageHandler<TokenHandler>());
```

Each interface has its own named HTTP client. The host adds its handlers with `configureHttp`, for example a handler that adds a token. Each setup method binds its options from its own section under the root of `AddMsgHatch`, by default `MsgHatch:RegistryApiClient` and `MsgHatch:DeliveryApiClient`, and a value from code wins. An overload takes the base address: `UseRegistryApiClient(new Uri("https://api.example.com/"))`.

`GetOutgoingAttachmentAsync` of the delivery client reads one attachment file of an outgoing message with its file name and its content type, and gives a stream that reads the response body while it comes. Dispose the stream, because it holds the response open. A negative position gives `FailureTypes.ValidationFailed` with no HTTP call.

`UseTenantApiClient` selects the client of `ITenantQueries` and `ITenantCommands` of the tenant routes of `MapMsgHatchTenants`, with the options of the section `TenantApiClient`. Each call runs `TenantEntryRules` first, and a command of a tenant key gives `Rejected`, with no HTTP call.

## Traffic client

`UseTrafficApiClient` selects the client of the traffic hub of `MapMsgHatchTraffic` for `ITrafficQueries`, for example for the live traffic page of `MsgHatch.AdminUI.Blazor`:

[//]: # (snippet: traffic)
```csharp
services.AddMsgHatch(o => o.Roles = MsgHatchRoles.None)
    .UseTrafficApiClient(o => o.AccessTokenProvider = tokens.GetTokenAsync);
```

The client sends the token of `AccessTokenProvider` in the header `Authorization` of each connection. `GetScopesAsync` uses a connection for one call, and each watch has its own connection. When the connection of a watch ends, the watch gives `FailureTypes.Unavailable` one time, connects again after 1, 2, and 5 seconds and then each 10 seconds, and starts a new watch. It skips each second that it gave before, so the kept seconds of the server fill the gap. A refused watch gives `FailureTypes.Rejected`, and a 401 or a 403 of the connection gives `Rejected` too. The parameter `configureConnection` changes the other options of each connection, for example a header or the transports. The client works with Native AOT, because it reads the hub with the JSON of `MsgHatch.Api.Contracts`.

The client is a service of the host, so all its connections use one identity: the token of `AccessTokenProvider`. So the live traffic page of an admin host shows each tenant and company that this token can watch, also to a user whose own role can watch less, for example a `TenantAdmin` of one tenant. Give the traffic pages only to the users that may see each scope of the token, or give the host a token with only the scopes of its users.

## Options

[//]: # (options: RegistryApiClientOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `BaseAddress` | `Uri?` | none | Required. The absolute URI of the host of the API, with `https`, or with `http` only for a loopback address. |
| `Prefix` | `string` | `/registry` | Required. The prefix of `MapMsgHatchRegistry` on the host. |
| `Timeout` | `TimeSpan` | `00:00:30` | 1 second to 10 minutes. A request that is too slow gives `FailureTypes.Unavailable`. |

[//]: # (snippet: registry-options)
```json
{
  "MsgHatch": {
    "RegistryApiClient": {
      "BaseAddress": "https://msghatch.example.com/",
      "Prefix": "/admin/registry",
      "Timeout": "00:01:00"
    }
  }
}
```

[//]: # (options: TenantApiClientOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `BaseAddress` | `Uri?` | none | Required. The absolute URI of the host of the API, with `https`, or with `http` only for a loopback address. |
| `Prefix` | `string` | `/tenants` | Required. The prefix of `MapMsgHatchTenants` on the host. |
| `Timeout` | `TimeSpan` | `00:00:30` | 1 second to 10 minutes. A request that is too slow gives `FailureTypes.Unavailable`. |

[//]: # (snippet: tenant-options)
```json
{
  "MsgHatch": {
    "TenantApiClient": {
      "BaseAddress": "https://msghatch.example.com/",
      "Prefix": "/admin/tenants",
      "Timeout": "00:00:45"
    }
  }
}
```

[//]: # (options: DeliveryApiClientOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `BaseAddress` | `Uri?` | none | Required. The absolute URI of the host of the API, with `https`, or with `http` only for a loopback address. |
| `Prefix` | `string` | `/delivery` | Required. The prefix of `MapMsgHatchDelivery`, `MapMsgHatchDeliveryContent`, and `MapMsgHatchDeliveryGlobal` on the host. |
| `Timeout` | `TimeSpan` | `00:00:30` | 1 second to 10 minutes. A request that is too slow gives `FailureTypes.Unavailable`. |

[//]: # (snippet: delivery-options)
```json
{
  "MsgHatch": {
    "DeliveryApiClient": {
      "BaseAddress": "https://msghatch.example.com/",
      "Prefix": "/admin/delivery",
      "Timeout": "00:01:00"
    }
  }
}
```

[//]: # (options: TrafficApiClientOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `BaseAddress` | `Uri?` | none | Required. The absolute URI of the host of the hub, with `https`, or with `http` only for a loopback address. |
| `HubPath` | `string` | `/hubs/traffic` | Required. The path of `MapMsgHatchTraffic` on the host. |
| `AccessTokenProvider` | `Func<Task<string?>>?` | none | Only from code. Gives the token of each connection, or null for no token. |

[//]: # (snippet: traffic-options)
```json
{
  "MsgHatch": {
    "TrafficApiClient": {
      "BaseAddress": "https://msghatch.example.com/",
      "HubPath": "/admin/hubs/traffic"
    }
  }
}
```

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Api.Contracts](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Api.Contracts)
- [MsgHatch.AspNetCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.AspNetCore)
- [MsgHatch.AdminUI.Blazor](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.AdminUI.Blazor)
