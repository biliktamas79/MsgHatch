# MsgHatch.Subscriptions.Api.Client

The HTTP client of the subscription management API of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The package implements `ISubscriptionQueries`, `ISubscriptionCommands`, and `IRoutingVerifier` over HTTP, against the endpoints of `MsgHatch.Subscriptions.AspNetCore` on another host. It calls the routes with no `/me`, for an admin UI.

The client runs the rules of each call first, so an input that breaks a rule gives the error of the rule with no HTTP call. A create is not idempotent, so a host does not add a retry handler.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Api.Client
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch(o => o.Roles = MsgHatchRoles.None)
    .UseSubscriptionApiClient(configureHttp: http => http.AddHttpMessageHandler<TokenHandler>());
```

`UseSubscriptionApiClient` selects the client for the three interfaces. `UseSubscriptionQueriesApiClient` selects it for the queries and the verifier, and `UseSubscriptionCommandsApiClient` for the commands. Each interface has its own named HTTP client, and the host adds its handlers with `configureHttp`. The options bind from the section `SubscriptionApiClient` under the root of `AddMsgHatch`, by default `MsgHatch:SubscriptionApiClient`, and a value from code wins. `UseSubscriptionApiClient` keeps one options instance for both clients, and `IOptions<SubscriptionApiClientOptions>` gives it. A call of `UseSubscriptionQueriesApiClient` or `UseSubscriptionCommandsApiClient` keeps its own named options, so the queries and the commands can use two hosts. `services.Configure<SubscriptionApiClientOptions>` changes only the options of `UseSubscriptionApiClient`.

## Options

[//]: # (options: SubscriptionApiClientOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `BaseAddress` | `Uri?` | none | Required. The absolute URI of the host of the API, with `https`, or with `http` only for a loopback address. |
| `Prefix` | `string` | `/subscriptions` | Required. The prefix of `MapMsgHatchSubscriptions` on the host. |
| `Timeout` | `TimeSpan` | `00:00:30` | 1 second to 10 minutes. A request that is too slow gives `FailureTypes.Unavailable`. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "SubscriptionApiClient": {
      "BaseAddress": "https://api.example.com/"
    }
  }
}
```

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Subscriptions.Api.Contracts](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Api.Contracts)
- [MsgHatch.Subscriptions.AspNetCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.AspNetCore)
- [MsgHatch.Subscriptions.AdminUI.Blazor](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.AdminUI.Blazor)
