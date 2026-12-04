# MsgHatch.Subscriptions.AdminUI

The Blazor admin pages of the subscriptions of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch): the list and the edit page of a subscription, the page of the routing verification, and a column "Subscriptions" of the message types page of `MsgHatch.AdminUI`.

The pages call `ISubscriptionQueries`, `ISubscriptionCommands`, and `IRoutingVerifier` of the host, usually the HTTP client of `MsgHatch.Subscriptions.Api.Client`. The pages use the layout of `MsgHatch.AdminUI`. A page sets no render mode (D239), so the host sets Interactive Server or Interactive WebAssembly for the whole app, for example `<Routes @rendermode="InteractiveServer" />` in `App.razor`. When the host sets a render mode only on its own pages, the admin pages render as static HTML, and their buttons do nothing. A page loads its data only in an interactive render: a prerender makes no API call, and a host with no interactive render mode shows no data (I-9, I-10).

## Install

```shell
dotnet add package MsgHatch.Subscriptions.AdminUI
```

## Setup

The host selects the API client, for example `UseSubscriptionApiClient` of `MsgHatch.Subscriptions.Api.Client` with `MsgHatchRoles.None`, and adds the pages:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatchSubscriptionsAdminUI();
```

The host maps the pages with the assembly of `SubscriptionAdminRoutes` as an additional assembly of its router, and registers the policy `AdminUIPolicy.Name` of each page, as `MsgHatch.AdminUI` describes. The package has no options.

## Version history

### 0.16.1 (2026-12-03)

- Each page and the subscription editor cancel their calls when they close, and make no navigation and no callback after a call that the close cancelled (D384).
- A page loads its data only when `RendererInfo.IsInteractive` is true, so a prerender makes no API call, and the page loads its data one time (I-9).
- The page Routing verification uses the layout of an admin page: Back on the left, and "Run the verification" on the right of its actions (D261, D264, I-18).
- The edit page of a subscription has a `NavigationLock`: before a navigation that loses the changes that are not saved, the page asks with the `confirm` function of the browser, and the browser asks before a reload or a close of the tab. A confirmed delete opens the list with no second question (I-21).
- The README says that the host sets an interactive render mode for the whole app, because a page sets no render mode (I-10).

### 0.16.0 (2026-12-02)

- The subscription list reads one page of the API at a time, with the buttons Previous and Next (D377). The store applies the level and the message type. The page applies the other filters to the items of each page, so a page can show fewer rows than the API gave. The column "Subscriptions" of the message types page reads the counts with one call.
- Breaking: each component is sealed (D380). A host uses the pages and does not derive from them.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- The subscription editor saves the recipient kind `Addresses`, and shows that the address lists are in the settings JSON (D351). The list shows the text `Addresses` for it.

### 0.12.0 (2026-12-01)

- Breaking: each page has `[Authorize(Policy = AdminUIPolicy.Name)]` of `MsgHatch.AdminUI` (D358). The host registers the policy, and its router uses `AuthorizeRouteView`.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the subscription list and edit pages, the routing verification page, and the column of the message types page, with `AddMsgHatchSubscriptionsAdminUI`.
