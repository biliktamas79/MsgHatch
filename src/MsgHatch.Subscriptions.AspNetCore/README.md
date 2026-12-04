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
    o.Channels.Add(EmailChannel.Id);
}).RequireAuthorization();
```

## Pages and counts

The list route `GET {prefix}` gives one page of the subscriptions in the order of their ids, as `{ "items": [...], "next": "..." }` (D377). The query value `limit` sets the size of the page, from 1 to 500, and is 100 by default. `next` is the id of the last item of a full page, and null on the last page. The next request gives it as the query value `after`. The route `GET {prefix}/counts` takes the same filters with no `limit` and no `after`, and gives the count of the subscriptions of each message type and level, as `[{ "messageType": "B", "level": "Company", "count": 2 }]`. The `/me` group has both routes for the signed-in user.

## Tenants

An administrator route uses the data of the tenant of the query value `tenantId` only when the host allows it (D369). `MapMsgHatchSubscriptions` takes options with `CanAccess`, a function of the caller, the tenant or null, and a cancellation token:

[//]: # (snippet: tenants)
```csharp
app.MapMsgHatchSubscriptions(configure: o => o.CanAccess = (caller, tenant, ct) =>
        ValueTask.FromResult(tenant is not { } id || caller.HasClaim("tenant", id.Value)))
    .RequireAuthorization("SubscriptionAdmin");
```

With no `CanAccess`, a request with `tenantId` gives 403 `Rejected`, and a request with no `tenantId` runs as before, so a host with no tenants needs no setup. With `CanAccess`, each request asks it, also a request with no tenant, which gives null. A refusal gives 403 `Rejected`, and a `tenantId` that is not valid, or a second `tenantId`, gives 400 before the function. The `/me` routes take the tenant from `CurrentTenant`, so they ask nothing. When the host registers `ITenantSource`, a `tenantId` that its `ContainsAsync` does not find gives 404 `NotFound` before the route resolves a service, so an unknown tenant makes no service and no file.

## Options

The options of both map methods are code only, with no configuration section:

[//]: # (options: SubscriptionEndpointOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `CanAccess` | `Func<ClaimsPrincipal, TenantId?, CancellationToken, ValueTask<bool>>?` | none | Gives true when the caller may use the data of the tenant, or of no tenant for null. With no function, a `tenantId` gives 403. |

[//]: # (options: MySubscriptionEndpointOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `CurrentUser` | `Func<ClaimsPrincipal, UserId?>?` | none | Required. Gives the user id of the signed-in user. A null user id gives 403. |
| `CurrentTenant` | `Func<ClaimsPrincipal, TenantId?>?` | none | Gives the tenant of the signed-in user for the `/me` routes. With no function, the `/me` routes use no tenant. |
| `Channels` | `ISet<ChannelId>` | empty | The channels that the signed-in user can name in a subscription. A create or an update with another channel gives 403 `Rejected`, and `GET /me/channels` gives only these channels. An empty set allows only an opt-out with no channel. |

## Version history

### 0.18.0 (2026-12-04)

- An error of the new types `Errors.Unauthenticated` and `Errors.CredentialsUnavailable` of `MsgHatch.Domain` gives the status 503 with its `errorType` (D440). A 401 tells a client that the server refused its own token, so the credential errors of a channel never give 401.

### 0.16.1 (2026-12-03)

- A request body with the content type `application/json` and a charset that .NET does not know, for example `charset=bogus`, gives 415 and calls no service (H-10). Before, it gave 500.

### 0.16.0 (2026-12-02)

- Breaking: the list route gives `{ "items": [...], "next": ... }` in place of a JSON array, and takes the query values `limit` and `after` (D377). The new route `GET {prefix}/counts`, also in the `/me` group, gives the count of each message type and level.
- Breaking: A query with two `tenantId` values gives 400 `ValidationFailed` before `CanAccess`. Version 0.15.0 read them as one text with a comma (D385).
- Breaking: the `/me` routes accept only the channels of the new option `MySubscriptionEndpointOptions.Channels`, and `GET /me/channels` gives only these channels. The set is empty by default, so a host adds each channel that its end users can choose. A create or an update with another channel gives 403 `Rejected` (C-3 of D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.15.0 (2026-12-02)

- Breaking: an administrator route with the query value `tenantId` gives 403 `Rejected` when the host gives no `CanAccess` (D369). `MapMsgHatchSubscriptions` takes the last parameter `configure` with `SubscriptionEndpointOptions.CanAccess`, a function of the caller, the tenant or null, and a cancellation token, and a request with no `tenantId` runs as before, so a host with no tenants changes nothing. With a function, each request asks it, also a request with no tenant, and a refusal gives 403. A `tenantId` that is not valid gives 400 before the function. The `/me` routes ask nothing.
- The problem details of a server error have one fixed `detail`: for `Unavailable`, `Exception`, and `SerializationFailed`, and for each error with an exception (D367). The message of such an error can have the text of an exception, for example a file path or a value of a key. Each other error keeps its message as the detail.
- When the host registers `ITenantSource`, a route asks its `ContainsAsync` for the query value `tenantId` before it resolves a keyed service (D370). A tenant that the source does not find gives 404 `NotFound`, so it makes no service and no file. An error of the source gives that error.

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
