# MsgHatch.Subscriptions.AdminUI.Blazor

The Blazor admin pages of the subscriptions of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch): the list and the edit page of a subscription, the page of the routing verification, and a column "Subscriptions" of the message types page of `MsgHatch.AdminUI.Blazor`.

A Razor class library: your Blazor host maps its pages.

The pages call `ISubscriptionQueries`, `ISubscriptionCommands`, and `IRoutingVerifier` of the host, usually the HTTP client of `MsgHatch.Subscriptions.Api.Client`. The pages use the layout of `MsgHatch.AdminUI.Blazor`. A page sets no render mode, so the host sets Interactive Server or Interactive WebAssembly for the whole app, for example `<Routes @rendermode="InteractiveServer" />` in `App.razor`. When the host sets a render mode only on its own pages, the admin pages render as static HTML, and their buttons do nothing. A page loads its data only in an interactive render: a prerender makes no API call, and a host with no interactive render mode shows no data (I-9, I-10).

## Install

```shell
dotnet add package MsgHatch.Subscriptions.AdminUI.Blazor
```

## Quick start

The host selects the API client, for example `UseSubscriptionApiClient` of `MsgHatch.Subscriptions.Api.Client` with `MsgHatchRoles.None`, and adds the pages:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatchSubscriptionsAdminUI();
```

The host maps the pages with the assembly of `SubscriptionAdminRoutes` as an additional assembly of its router, and registers the policy `AdminUIPolicy.Name` of each page, as `MsgHatch.AdminUI.Blazor` describes. The package has no options.

`SubscriptionEditor` holds the form of the edit page and of the dialog of a new subscription. It loads again only when its `Id` changes, so a new render of the page or the dialog keeps the draft.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Subscriptions.Api.Client](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Api.Client)
- [MsgHatch.Subscriptions.AspNetCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.AspNetCore)
- [MsgHatch.AdminUI.Blazor](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.AdminUI.Blazor)
