# MsgHatch.AdminUI

The Blazor admin pages of [MsgHatch](https://github.com/biliktamas79/MsgHatch): the pages of the channels and the message types, with their edit pages, the check, the pause, and the resume of a channel, the delivery pages of the traffic, the outbox, and the inbox, and the live traffic page with its stacked bars of each second. It also has the shared parts of all MsgHatch admin pages: the list and edit layouts, the pager, the dialogs, and the text of each error type.

The pages call `IRegistryQueries`, `IRegistryCommands`, `IDeliveryQueries`, `IDeliveryCommands`, and `ITrafficQueries` of the host, usually the clients of `MsgHatch.Api.Client`. A page sets no render mode (D239), so the host sets Interactive Server or Interactive WebAssembly for the whole app, for example `<Routes @rendermode="InteractiveServer" />` in `App.razor`. When the host sets a render mode only on its own pages, the admin pages render as static HTML, and their buttons do nothing. A page loads its data only in an interactive render: a prerender makes no API call, and a host with no interactive render mode shows no data (I-9, I-10). The pages use the CSS classes and the color variables of Bootstrap 5, which the host loads, so the host also selects the dark mode.

## Install

```shell
dotnet add package MsgHatch.AdminUI
```

## Setup

The host selects the API clients, for example `UseRegistryApiClient` and `UseDeliveryApiClient` of `MsgHatch.Api.Client` with `MsgHatchRoles.None`, and adds the pages:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatchAdminUI();
```

The host maps the pages with the assembly of the pages as an additional assembly of its router: `MapRazorComponents<App>().AddAdditionalAssemblies(typeof(RegistryAdminRoutes).Assembly)`.

Each page of the MsgHatch admin UI packages requires the authorization policy `AdminUIPolicy.Name`, `MsgHatchAdmin` (D358). The host registers it, for example with `AddAuthorization(o => o.AddPolicy(AdminUIPolicy.Name, p => p.RequireRole("MsgHatchAdmin")))`, and calls `AddCascadingAuthenticationState`. Its router uses `AuthorizeRouteView`, not `RouteView`, so the policy also applies to each navigation in the circuit, and not only to the first request of a page.

The live traffic page at `/msghatch/live-traffic` watches a tenant or one company through `ITrafficQueries`, for example the client of `UseTrafficApiClient`, or the in-process monitor of `UseTrafficMonitoring`. It groups the closed seconds into 60 bars of its interval of 1 to 10 seconds, and its switch "Test traffic" shows or hides the test messages with no call to the server. The tenant pages at `/msghatch/tenants` list, add, change, and delete the tenants of the tenant registry through `ITenantQueries` and `ITenantCommands`, for example the client of `UseTenantApiClient` (D394). `RegistryAdminRoutes`, `DeliveryAdminRoutes`, and `TenantAdminRoutes` hold the routes of the pages, for a menu of the host. The host adds the authorization, loads the bundle of the scoped styles `{assembly}.styles.css`, and serves the static web assets of the package, for example with `MapStaticAssets`. A dialog imports the module `_content/MsgHatch.AdminUI/adminDialog.js`, and with no module it shows with no focus and no close with Escape. `AddMessageTypeColumn<TColumn>` adds a column of another package to the message types page. The package has no options.

The admin UI example of the repository shows a complete host: [`AdminUiApplication.cs`](https://github.com/biliktamas79/MsgHatch/blob/main/examples/AdminUiExample/AdminUiApplication.cs).

## Version history

### 0.18.0 (2026-12-04)

- `OutgoingMessagePage` shows the response of the provider of a try under its provider message id (D409).

### 0.17.0 (2026-12-04)

- The tenant pages of the tenant registry (D394): `TenantListPage` at `/msghatch/tenants` with the pages of the cursor of the server, and `TenantEditPage` at `/msghatch/tenants/new` and `/msghatch/tenants/{tenant}/edit` with a delete in `DeleteDialog`. `TenantAdminRoutes` holds their routes, and escapes the tenant id as one segment. The delete dialog tells that a delete removes the entry only, and that the messages, the subscriptions, and the templates of the tenant stay (D395). The pages use `ITenantQueries` and `ITenantCommands` of `TenantKey.None`, and `AddMsgHatchAdminUI` keeps them in a trimmed host.
- `CursorPager` has the texts `NewerText` and `OlderText` of its two buttons, by default Newer and Older.

### 0.16.1 (2026-12-03)

- The page Live traffic renders at most one time each second, so the backfill of the kept seconds renders one time at its end, and not one time for each second (I-4). Its history computes the bars one time for each change of its seconds or its interval.
- Each page and dialog that calls an API cancels its calls when it closes, and makes no navigation and no callback after a call that its close cancelled (D384). The page Live traffic starts no watch after its close (I-2).
- A page loads its data only when `RendererInfo.IsInteractive` is true, so a prerender makes no API call, and the page loads its data one time (I-9).
- The page Live traffic reads the scopes again each 5 seconds while it can watch no scope, so a tenant that starts later shows with no reload of the page (I-11). `TrafficHistory.Interval` keeps a value below 1 as 1 (I-12).
- Purge on the page Traffic, and Retry and Cancel on the pages of an outgoing and a received message, are disabled while their call runs, and a second click makes no second call (I-13).
- The filters Message type and Channel of the delivery pages check a name with `MessageType.Create` and `ChannelId.Create`, so the error text of a name that breaks the rule is the text of the domain (I-19).
- The pages Edit channel and Edit message type have a `NavigationLock`: before a navigation that loses the changes that are not saved, the page asks with the `confirm` function of the browser, and the browser asks before a reload or a close of the tab (I-21).
- The README says that the host sets an interactive render mode for the whole app, because a page sets no render mode (I-10).
- `AdminDialog` is a `<dialog>` that opens with `showModal`, so it takes the focus, the page under it is inert, and Escape clicks the first button on the bottom left, for example Cancel (I-8). Before, the focus stayed on the page, Escape did nothing, and a user could tab to the page under the dialog. The dialog imports the module `_content/MsgHatch.AdminUI/adminDialog.js` of the static web assets of the package. When the browser closes the dialog, for example on a second Escape with no click between, the dialog opens again as a modal dialog, so only its page closes it.

### 0.16.0 (2026-12-02)

- Breaking: `TrafficBarData` has `FromUtc` and `ToUtc` in place of `StartUtc` and `EndUtc`, and each public type of the live traffic page has its own file (D379).
- Breaking: each component is sealed, and the required parameters `DeleteDialog.Confirmed`, `AdminDialog.Title`, `AdminListPage.Title`, and `AdminList.Row` have `[EditorRequired]` (D380). A page of a host uses the components and does not derive from them.
- `TrafficBar`, `TrafficBarData`, and `TrafficOutgoingRow` compare the items of their lists and dictionaries in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, they compared the lists by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- The outbox filter accepts the target kind `Addresses` with a target id or with an empty one (D352).

### 0.12.0 (2026-12-01)

- Breaking: each page has `[Authorize(Policy = AdminUIPolicy.Name)]`, with the policy name `MsgHatchAdmin` (D358). The host registers the policy, and its router uses `AuthorizeRouteView`, so the check also runs on each navigation in the circuit. Before, the pages had no authorization, so a user of a page with a weaker policy could navigate to them in the circuit.

### 0.11.0 (2026-12-01)

- The live traffic page `LiveTrafficPage` at `/msghatch/live-traffic` (`DeliveryAdminRoutes.LiveTraffic`) with `TrafficHistory` (D348): the selects of the tenant, the company, and the interval, the switch of the test traffic, the stacked bars with the axes and the tooltips, and the tables of the latest bar. It watches through `ITrafficQueries` of `MsgHatch.Domain` 0.11.0. `AddMsgHatchAdminUI` keeps the page in a trimmed host.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.AspNetCore.Components.Web` within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.2.0 (2026-11-23)

- The outbox page lists the target kind `Tenant`, and filters by a tenant target with an empty target id. A tenant target with an id gives a validation error.

### 0.1.0 (2026-11-22)

- The first version: the pages of the channels, the message types, and the delivery with `AddMsgHatchAdminUI`, and the shared layout of the admin pages.
