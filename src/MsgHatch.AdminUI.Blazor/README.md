# MsgHatch.AdminUI.Blazor

The Blazor admin pages of [MsgHatch](https://github.com/biliktamas79/MsgHatch): the pages of the channels and the message types, with their edit pages, the check, the pause, and the resume of a channel, the delivery pages of the traffic, the outbox, and the inbox, and the live traffic page with its stacked bars of each second. It also has the shared parts of all MsgHatch admin pages: the list and edit layouts, the pager, the dialogs, and the text of each error type.

A Razor class library: your Blazor host maps its pages.

The pages call `IRegistryQueries`, `IRegistryCommands`, `IDeliveryQueries`, `IDeliveryCommands`, and `ITrafficQueries` of the host, usually the clients of `MsgHatch.Api.Client`. A page sets no render mode, so the host sets Interactive Server or Interactive WebAssembly for the whole app, for example `<Routes @rendermode="InteractiveServer" />` in `App.razor`. When the host sets a render mode only on its own pages, the admin pages render as static HTML, and their buttons do nothing. A page loads its data only in an interactive render: a prerender makes no API call, and a host with no interactive render mode shows no data. The pages use the CSS classes and the color variables of Bootstrap 5, which the host loads, so the host also selects the dark mode.

## Install

```shell
dotnet add package MsgHatch.AdminUI.Blazor
```

## Quick start

The host selects the API clients, for example `UseRegistryApiClient` and `UseDeliveryApiClient` of `MsgHatch.Api.Client` with `MsgHatchRoles.None`, and adds the pages:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatchAdminUI();
```

The host maps the pages with the assembly of the pages as an additional assembly of its router: `MapRazorComponents<App>().AddAdditionalAssemblies(typeof(RegistryAdminRoutes).Assembly)`.

Each page of the MsgHatch admin UI packages requires the authorization policy `AdminUIPolicy.Name`, `MsgHatchAdmin`. The host registers it, for example with `AddAuthorization(o => o.AddPolicy(AdminUIPolicy.Name, p => p.RequireRole("MsgHatchAdmin")))`, and calls `AddCascadingAuthenticationState`. Its router uses `AuthorizeRouteView`, not `RouteView`, so the policy also applies to each navigation in the circuit, and not only to the first request of a page.

Each routable page of the admin UI packages also derives from the public abstract class `AdminPageBase`. Before each set of the parameters, the class asks `IAuthorizationService` for the policy `AdminUIPolicy.Name` with the user of `AuthenticationStateProvider`, and keeps no result. Only for a caller that the policy admits does the page run its lifecycle methods. So in a host whose router uses a plain `RouteView`, a caller that the policy refuses gets an empty page, and the page reads no API. A host with no authorization services gets an exception of the page, so the page stays closed.

The class also listens to `AuthenticationStateChanged` of `AuthenticationStateProvider`. At each change, it asks the policy again with the user of the new state. For a caller that the policy refuses, it does a forced load of the address of the page with `NavigationManager`, so the check of the new load gives the empty page, and the timers and the connections of the old page end. It does this only when its last check admitted the caller, so a page that is already empty for a refused caller gets no more load. A change that the policy admits does nothing. A provider that reports no change of the authentication state leaves the gap: an open page stays visible until the next navigation. `AuthorizeRouteView` gets the new state through the cascading authentication state, so a host with it does not have this gap. The class implements `IDisposable`, and removes its handler at its dispose. After its dispose, it does nothing for a change, also for a state that was pending at the dispose. A page with its own dispose overrides `Dispose(bool)` and calls the base method, and a page with `IAsyncDisposable` calls `Dispose()` in its `DisposeAsync`, because the renderer calls only `DisposeAsync` of such a page.

The live traffic page at `/msghatch/live-traffic` watches a tenant or one company through `ITrafficQueries`, for example the client of `UseTrafficApiClient`, or the in-process monitor of `UseTrafficMonitoring`. It groups the closed seconds into 60 bars of its interval of 1 to 10 seconds, and its switch "Test traffic" shows or hides the test messages with no call to the server. The tenant pages at `/msghatch/tenants` list, add, change, and delete the tenants of the tenant registry through `ITenantQueries` and `ITenantCommands`, for example the client of `UseTenantApiClient`. A save of a new tenant with an id that exists shows that the id exists. The page of an outgoing or a received message asks in a dialog before "Cancel the message", as "Cancel filtered" of a list does. `RegistryAdminRoutes`, `DeliveryAdminRoutes`, and `TenantAdminRoutes` hold the routes of the pages, for a menu of the host. The host adds the authorization, loads the bundle of the scoped styles `{assembly}.styles.css`, and serves the static web assets of the package, for example with `MapStaticAssets`. A dialog imports the module `_content/MsgHatch.AdminUI.Blazor/adminDialog.js`, and with no module it shows with no focus and no close with Escape. After "Show content", the page of an outgoing message shows a button for each attachment of its email, which downloads the file. The page reads the names from the member `attachments` of the envelope JSON, with `fileName` in each item, so the envelope of another channel with files needs the same JSON shape. `AdminDownloads.DownloadAsync` streams a file of a page to the browser through the connection of the page and the module `_content/MsgHatch.AdminUI.Blazor/adminDownload.js`, which saves it with its name, so no address with the token of an API reaches the browser. `AddMessageTypeColumn<TColumn>` adds a column of another package to the message types page. The package has no options.

The admin UI example of the repository shows a complete host: [`AdminUiApplication.cs`](https://github.com/biliktamas79/MsgHatch/blob/main/examples/AdminUiExample/AdminUiApplication.cs).

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Api.Client](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Api.Client)
- [MsgHatch.AspNetCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.AspNetCore)
- [MsgHatch.Subscriptions.AdminUI.Blazor](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.AdminUI.Blazor)
- [MsgHatch.Templates.AdminUI.Blazor](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Templates.AdminUI.Blazor)
