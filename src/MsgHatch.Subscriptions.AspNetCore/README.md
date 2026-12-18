# MsgHatch.Subscriptions.AspNetCore

The ASP.NET Core HTTP endpoints of the subscription management API of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The endpoints call `ISubscriptionQueries`, `ISubscriptionCommands`, and `IRoutingVerifier` of the host, as minimal API endpoints with a source-generated request delegate.

The endpoints accept each company id and user id in their filters and drafts. Protect them with an administrator policy, and give the end users only the `/me` routes, which are a separate route group.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.AspNetCore
```

## Quick start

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

Each group requires authorization, also when the host does not call `RequireAuthorization`, so the default policy of the host applies. The policy that the host adds on the returned group also applies, so the call `.RequireAuthorization()` on the `/me` group adds no other rule. A host with no authorization services serves no route of a group. A host that wants anonymous routes, for example a test host, calls `.AllowAnonymous()` on the returned group.

## Pages and counts

The list route `GET {prefix}` gives one page of the subscriptions in the order of their ids, as `{ "items": [...], "next": "..." }`. The query value `limit` sets the size of the page, from 1 to 500, and is 100 by default. `next` is the id of the last item of a full page, and null on the last page. The next request gives it as the query value `after`. Both routes take the optional filters `messageType`, `companyId`, `userId`, `level`, `kind` (`Channel` or `OptOut`), `channel` (a channel name, for example `Email`), and `mandatory` (`true` or `false`). A value that is not valid gives the status 400. The route `GET {prefix}/counts` takes the same filters with no `limit` and no `after`, and gives the count of the subscriptions of each message type and level, as `[{ "messageType": "B", "level": "Company", "count": 2 }]`. The `/me` group has both routes for the signed-in user.

## Tenants

An administrator route uses the data of the tenant of the query value `tenantId` only when the host allows it. `MapMsgHatchSubscriptions` takes options with `CanAccess`, a function of the caller, the tenant or null, and a cancellation token:

[//]: # (snippet: tenants)
```csharp
app.MapMsgHatchSubscriptions(configure: o => o.CanAccess = (caller, tenant, ct) =>
        ValueTask.FromResult(tenant is not { } id || caller.HasClaim("tenant", id.Value)))
    .RequireAuthorization("SubscriptionAdmin");
```

With no `CanAccess`, a request with `tenantId` gives 403 `Rejected`, and a request with no `tenantId` runs as before, so a host with no tenants needs no setup. With `CanAccess`, each request asks it, also a request with no tenant, which gives null. A refusal gives 403 `Rejected`, and a `tenantId` that is not valid, or a second `tenantId`, gives 400 before the function. The `/me` routes take the tenant from `CurrentTenant`, so they ask no `CanAccess`. When the host has a tenant source, `MapMsgHatchMySubscriptions` needs `CurrentTenant`: with no function, it throws `ArgumentException` at the map, so the host fails at its start, and never puts the users of each tenant into the store of no tenant. A host with tenants that wants the `/me` routes with no tenant sets `o.CurrentTenant = _ => null` on purpose. A host that keeps the tenant of a user in a claim reads it there:

[//]: # (snippet: tenants-me)
```csharp
app.MapMsgHatchMySubscriptions(o =>
{
    o.CurrentUser = user => user.FindFirstValue("sub") is { } id ? UserId.Create(id).Value : null;
    o.CurrentTenant = user => user.FindFirstValue("tenant") is { } id ? TenantId.Create(id).Value : null;
    o.Channels.Add(EmailChannel.Id);
}).RequireAuthorization();
```

When the host registers `ITenantSource`, a `tenantId` that its `ContainsAsync` does not find gives 404 `NotFound` before the route resolves a service, so an unknown tenant makes no service and no file. The `/me` routes ask the same for a tenant of `CurrentTenant` that is not null, and an error of the source gives that error.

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
| `CurrentTenant` | `Func<ClaimsPrincipal, TenantId?>?` | none | Gives the tenant of the signed-in user for the `/me` routes. Required in a host with a tenant source, where no function makes the map throw. In a host with no tenant source, no function gives the `/me` routes no tenant. With a tenant source, a tenant that its `ContainsAsync` does not find gives 404 `NotFound` on each `/me` route. |
| `Channels` | `ISet<ChannelId>` | empty | The channels that the signed-in user can name in a subscription. A create or an update with another channel gives 403 `Rejected`, and `GET /me/channels` gives only these channels. An empty set allows only an opt-out with no channel. |

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Subscriptions.Api.Contracts](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Api.Contracts)
- [MsgHatch.Subscriptions.Api.Client](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Api.Client)
- [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions)
