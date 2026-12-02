# MsgHatch.Subscriptions.AspNetCore

The ASP.NET Core HTTP endpoints of the subscription management API of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The endpoints call `ISubscriptionQueries`, `ISubscriptionCommands`, and `IRoutingVerifier` of the host, as minimal API endpoints with a source-generated request delegate.

The endpoints accept each company id and user id in their filters and drafts. Protect them with an administrator policy, and give the end users only the `/me` routes, which are a separate route group.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.AspNetCore
```

## Setup

The host registers the subscription router with `UseSubscriptions` of `MsgHatch.Subscriptions`, and then maps the endpoints:

[//]: # (snippet: setup)
```csharp
app.MapMsgHatchSubscriptions()
    .RequireAuthorization("SubscriptionAdmin");
```

The default prefix is `/subscriptions`. `MapMsgHatchMySubscriptions` maps the same endpoints under `{prefix}/me`, for the user-level subscriptions of the signed-in user only. It returns its own route group, so the policy of the administrator routes never reaches the `/me` routes, and each group gets its own policy:

[//]: # (snippet: setup-me)
```csharp
app.MapMsgHatchSubscriptions()
    .RequireAuthorization("SubscriptionAdmin");
app.MapMsgHatchMySubscriptions(o =>
{
    o.CurrentUser = user => user.FindFirstValue("sub") is { } id ? UserId.Create(id).Value : null;
}).RequireAuthorization();
```

## Options

The options of `MapMsgHatchMySubscriptions` are code only, with no configuration section. `MapMsgHatchSubscriptions` has no options:

[//]: # (options: MySubscriptionEndpointOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `CurrentUser` | `Func<ClaimsPrincipal, UserId?>?` | none | Required. Gives the user id of the signed-in user. A null user id gives 403. |
| `CurrentTenant` | `Func<ClaimsPrincipal, TenantId?>?` | none | Gives the tenant of the signed-in user for the `/me` routes. With no function, the `/me` routes use no tenant. |

## Version history

### 0.15.0 (2026-12-02)

- The problem details of a server error have one fixed `detail`: for `Unavailable`, `Exception`, and `SerializationFailed`, and for each error with an exception (D367). The message of such an error can have the text of an exception, for example a file path or a value of a key. Each other error keeps its message as the detail.

### 0.13.0 (2026-12-02)

- The subscription routes read the recipient kind `Addresses` with no users (D351). The address lists stay in the settings JSON.

### 0.12.0 (2026-12-01)

- Breaking: `MapMsgHatchSubscriptions(prefix)` maps only the administrator routes, and has no parameter `configure`. `MapMsgHatchMySubscriptions(configure, prefix)` maps the `/me` routes as a separate route group, so the policy of the administrator routes never reaches them (D357). Before, the `/me` group was a child of the returned group, so a host could not give the end users only the `/me` routes. `SubscriptionEndpointOptions` is now `MySubscriptionEndpointOptions`, and `CurrentUser` is required. The paths do not change.

### 0.9.0 (2026-11-26)

- The package compiles only the half of the internal error mapping that gives the HTTP status of an error type, so it has no code that it does not call. The API and the behavior do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the HTTP endpoints of the subscription management API and of the routing verification with `MapMsgHatchSubscriptions`.
