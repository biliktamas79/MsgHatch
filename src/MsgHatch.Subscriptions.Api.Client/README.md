# MsgHatch.Subscriptions.Api.Client

The HTTP client of the subscription management API of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The package implements `ISubscriptionQueries`, `ISubscriptionCommands`, and `IRoutingVerifier` over HTTP, against the endpoints of `MsgHatch.Subscriptions.AspNetCore` on another host. It calls the routes with no `/me`, for an admin UI.

The client runs the rules of each call first, so an input that breaks a rule gives the error of the rule with no HTTP call. A create is not idempotent, so a host does not add a retry handler.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Api.Client
```

## Setup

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
| `Timeout` | `TimeSpan` | `00:00:30` | 1 second to 10 minutes. A request that is too slow gives `Errors.Unavailable`. |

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

## Version history

### 0.16.1 (2026-12-03)

- A connection that ends during the read of a response body gives `Errors.Unavailable` (G-4). Before, the `IOException` came out of the client.
- `UseSubscriptionQueriesApiClient` and `UseSubscriptionCommandsApiClient` each keep their own named options, so the two calls can give two base addresses (H-15). Before, the two calls changed one options instance, so both clients used the values of the last call. `IOptions<SubscriptionApiClientOptions>` gives only the options of `UseSubscriptionApiClient`, and `services.Configure<SubscriptionApiClientOptions>` changes only these options. So a host that set the values of `UseSubscriptionQueriesApiClient` or `UseSubscriptionCommandsApiClient` with `services.Configure` sets them with the parameter `configure` or in the section `SubscriptionApiClient`. Else the startup validation fails, for example with no `BaseAddress`.
- Each await of the client uses `ConfigureAwait(false)`, also in the generated code, so a desktop app that blocks its UI thread on a call of the client does not deadlock (X-3).

### 0.16.0 (2026-12-02)

- Breaking: `GetSubscriptionsAsync` reads a page with the query values `limit` and `after`, and the new `CountSubscriptionsAsync` reads the route `/counts` (D377). The client checks the limit of a page, and the counts of the test users and the languages of a verification, before the HTTP call.
- Breaking: `SubscriptionApiClientOptionsValidator` is internal, because only the setup methods build it (D380). The setup validates the options at the start, as before.
- Breaking: The client runs the new checks of `SubscriptionDraftRules`, `SubscriptionQueryRules`, and `RoutingVerificationRules` first, and gives their error with no HTTP call (D385).
- Breaking: A `BaseAddress` with `http` fails the startup validation, except a loopback address, for example `http://localhost:5080/`, so a bearer token never goes as clear text over a network (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.9.0 (2026-11-26)

- The package compiles only the half of the internal error mapping that its generated HTTP calls use, so it has no code that it does not call. The API and the behavior do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constant `SubscriptionApiClientOptions.SectionName` is removed. `SubscriptionApiClientOptions.SectionKey` is `SubscriptionApiClient`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:SubscriptionApiClient`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.Extensions.Http` within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the HTTP client of the subscription management API and of the routing verification with `UseSubscriptionApiClient`.
