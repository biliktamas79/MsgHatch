# Version history of the 0.x versions

This file is the archive of the version histories that the package READMEs had until version 0.24.2 (D471).

- Each section has the entries of one project under `src/`, newest first.
- The text of each entry is the text of the README at the tag `phase-77`.
- No 0.x version went to nuget.org.
- No phase changes this file. `CHANGELOG.md` at the root of the repository starts at the first published version.

## MsgHatch.AdminUI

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

## MsgHatch.Api.Client

### 0.17.0 (2026-12-04)

- `UseTenantApiClient` and `TenantApiClientOptions`: the HTTP client of `ITenantQueries` and `ITenantCommands` of the tenant registry (D394), with the options of the section `TenantApiClient` under the root, by default `MsgHatch:TenantApiClient`. It escapes the tenant id of the path, runs `TenantEntryRules` first, and gives `Rejected` for a command of a tenant key, with no HTTP call.

### 0.16.1 (2026-12-03)

- A connection that ends during the read of a response body gives `Errors.Unavailable` (G-4). Before, the `IOException` came out of the client.
- The client of the traffic hub gives `Errors.SerializationFailed` when the hub gives the JSON null in place of the list of scopes or of a scope (H-17). Before, it gave a success with a null list.
- The delivery client and the registry client use the setup source of the template and the subscription clients (H-15). Their setup does not change.
- The section Traffic client says that all the connections of the client use the token of the host, so the token decides what each user of an admin host sees (I-3).
- Each await of the client uses `ConfigureAwait(false)`, also in the generated code, so a desktop app that blocks its UI thread on a call of the client does not deadlock (X-3).

### 0.16.0 (2026-12-02)

- Breaking: the delivery client sends the query values and the body values of a UTC time with the names of D379, so it needs the delivery routes of 0.16.0.
- Breaking: `DeliveryApiClientOptionsValidator`, `RegistryApiClientOptionsValidator`, and `TrafficApiClientOptionsValidator` are internal, because only the setup methods build them (D380). The setup validates the options at the start, as before.
- Breaking: The registry commands of a tenant key give the error of `DeliveryRules.CheckGlobalAction` with no HTTP call. The delivery and the registry clients run the new checks of `DeliveryRules` and `RegistryEntryRules` first (D385).
- The clients send the body `{}` with the content type `application/json` for each `POST` with no body, for example the resume of a channel (D385).
- Breaking: A `BaseAddress` with `http` fails the startup validation, except a loopback address, for example `http://localhost:5080/`, so a bearer token never goes as clear text over a network (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.11.0 (2026-12-01)

- The client of the traffic hub (D347): `UseTrafficApiClient` with `TrafficApiClientOptions` of the section `TrafficApiClient`, which implements `ITrafficQueries` of `MsgHatch.Domain` 0.11.0 over `Microsoft.AspNetCore.SignalR.Client`. A watch connects again after the end of its connection, and skips each second that it gave before. The package depends on `Microsoft.AspNetCore.SignalR.Client`.

### 0.9.0 (2026-11-26)

- The package compiles only the half of the internal error mapping that its generated HTTP calls use, so it has no code that it does not call. The API and the behavior do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constants `RegistryApiClientOptions.SectionName` and `DeliveryApiClientOptions.SectionName` are removed. `RegistryApiClientOptions.SectionKey` is `RegistryApiClient`, and `DeliveryApiClientOptions.SectionKey` is `DeliveryApiClient`, the keys of the sections under the root of `AddMsgHatch`, by default `MsgHatch:RegistryApiClient` and `MsgHatch:DeliveryApiClient`. The sections follow the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.Extensions.Http` within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the HTTP clients of the registry API with `UseRegistryApiClient` and of the delivery API with `UseDeliveryApiClient`.

## MsgHatch.Api.Contracts

### 0.18.0 (2026-12-04)

- The JSON of each publish try of `OutgoingMessageDetailResponse` has `providerResponse`, the text of the reply of the provider for a success, or null (D409).

### 0.17.0 (2026-12-04)

- The bodies of the tenant routes (D394): `TenantEntryRequest` of a save, `TenantEntryResponse` of one tenant, and `TenantPageResponse` of a page, with their JSON context `TenantEndpointJson`. `ToEntry` and `ToPage` give `Errors.SerializationFailed` for a tenant id that is not valid.

### 0.16.0 (2026-12-02)

- Breaking: each member of a UTC time of the delivery requests ends with `Utc`: `PurgeRequest.FinishedBeforeUtc`, and `CreatedFromUtc`, `CreatedToUtc`, and `DueBeforeUtc` of `InboxFilterRequest` and `OutboxFilterRequest`, also in the JSON (D379).
- Breaking: The JSON contexts read an enum value only as its name, so an integer, also an integer in a string, is invalid JSON and gives 400. A null value of a property that is not nullable is invalid JSON too (D385).
- `MessageCountResponse.ToCount` gives `Errors.SerializationFailed` for a status that is not known (D385).
- The request and response records with a list, for example `InboxFilterRequest` and `MessagePageResponse<T>`, compare the items of their lists and dictionaries in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, they compared the lists by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.11.0 (2026-12-01)

- `TrafficHubJson`, the source-generated JSON of the messages of the traffic hub (D347): `TrafficSecond` and the list of `TrafficScope` of `MsgHatch.Domain` 0.11.0, with camelCase names and enum values as text.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the bodies of the registry API and of the delivery API with their JSON contexts, and the error metadata of the HTTP APIs.

## MsgHatch.AspNetCore

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` and `EnableRequestDelegateGenerator` (D399), as `MsgHatch.Subscriptions.AspNetCore` and `MsgHatch.Templates.AspNetCore` do. So the request delegate generator writes the code of each endpoint of `MapMsgHatchDelivery`, `MapMsgHatchDeliveryContent`, `MapMsgHatchRegistry`, and `MapMsgHatchTenants` at build time, and a host can publish the package trimmed or with native AOT. The routes, the status codes, and the bodies do not change. The README shows the JSON setup of the traffic hub for a host with no reflection.

### 0.18.0 (2026-12-04)

- An error of the new types `Errors.Unauthenticated` and `Errors.CredentialsUnavailable` of `MsgHatch.Domain` gives the status 503 with its `errorType` (D440). A 401 tells a client that the server refused its own token, so the credential errors of a channel never give 401.

### 0.17.0 (2026-12-04)

- `MapMsgHatchTenants(prefix = "/tenants")` maps `GET {prefix}` with `limit` and `after`, and `GET`, `PUT`, and `DELETE {prefix}/{tenant}`, on `ITenantQueries` and `ITenantCommands` of `TenantKey.None` (D394). The routes take no `tenantId` and ask no `CanAccess`. The errors are problem details with `errorType`, as in the other routes. A route reads the tenant id from the raw request target of Kestrel, because the server keeps an escaped `/` of a route value as `%2F`.
- With `UseStoredTenants` or `UseConfiguredTenants` of `MsgHatch.Domain`, the check of D370 of the management routes asks the selected tenant source.

### 0.16.1 (2026-12-03)

- A request body with the content type `application/json` and a charset that .NET does not know, for example `charset=bogus`, gives 415 and calls no service (H-10). Before, it gave 500.

### 0.16.0 (2026-12-02)

- Breaking: `TrafficHubOptions.CanWatch` is `Func<ClaimsPrincipal, string?, string?, CancellationToken, ValueTask<bool>>`, and the hub awaits it, so a rule can read a database (D378).
- Breaking: the delivery routes read the query values `createdFromUtc`, `createdToUtc`, and `dueBeforeUtc`, and the body values `finishedBeforeUtc`, `createdFromUtc`, `createdToUtc`, and `dueBeforeUtc` (D379).
- Breaking: A query with two `tenantId` values gives 400 `ValidationFailed` before `CanAccess`. Version 0.15.0 read them as one text with a comma (D385).
- Breaking: `POST {prefix}/channels/{channel}/resume` requires the content type `application/json`, and else gives 415, as the routes with a body do (D385).
- Breaking: `MapMsgHatchTraffic` has no parameter `configure`. The host sets `TrafficHubOptions` in its services, for example with `services.Configure<TrafficHubOptions>(...)`, so the hub also reads them with Azure SignalR Service (D385).
- Breaking: a connection of the traffic hub has at most 10 watches at a time, and the next watch gives `Rejected` (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.15.0 (2026-12-02)

- Breaking: a delivery route with the query value `tenantId` gives 403 `Rejected` when the host gives no `CanAccess` (D369). `MapMsgHatchDelivery` and `MapMsgHatchDeliveryContent` take the last parameter `configure` with `DeliveryEndpointOptions.CanAccess`, a function of the caller, the tenant or null, and a cancellation token. Each group asks only its own function, and a request with no `tenantId` runs as before, so a host with no tenants changes nothing. With a function, each request asks it, also a request with no tenant, and a refusal gives 403. A `tenantId` that is not valid gives 400 before the function. The pause, resume, purge, and test data routes ask nothing.
- The problem details of a server error have one fixed `detail`: for `Unavailable`, `Exception`, and `SerializationFailed`, and for each error with an exception (D367). The message of such an error can have the text of an exception, for example a file path or a value of a key. Each other error keeps its message as the detail.
- When the host registers `ITenantSource`, a route asks its `ContainsAsync` for the query value `tenantId` before it resolves a keyed service (D370). A tenant that the source does not find gives 404 `NotFound`, so it makes no service and no file. An error of the source gives that error.

### 0.13.0 (2026-12-02)

- The delivery routes accept the target kind `Addresses` with a target id or with an empty one (D352).

### 0.11.0 (2026-12-01)

- The traffic hub (D346): `MapMsgHatchTraffic(pattern, configure)` maps a SignalR hub with `GetScopes` and the streaming method `Watch`, which streams the seconds of `ITrafficQueries` of `MsgHatch.Domain` 0.11.0. `TrafficHubOptions.CanWatch` holds the rules of the host, and with no rules each watch gives `Rejected`.

### 0.9.0 (2026-11-26)

- The package compiles only the half of the internal error mapping that gives the HTTP status of an error type, so it has no code that it does not call. The API and the behavior do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.0 (2026-11-23)

- The outbox filter of the query and of the bodies of a retry and a cancel accepts the target kind `Tenant` with no `targetId` or an empty one. A tenant target with a `targetId`, and each other target with no `targetId`, give 400.

### 0.1.0 (2026-11-22)

- The first version: the HTTP endpoints of the delivery management API with `MapMsgHatchDelivery` and `MapMsgHatchDeliveryContent`, and of the registry administration with `MapMsgHatchRegistry`.

## MsgHatch.Caching.FusionCache

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.

### 0.17.1 (2026-12-04)

- The backend implements the new member names `TryGetTenantListAsync` and `SetTenantListAsync` of `ITenantCacheBackend`.
- The README describes the setup with Redis.

### 0.17.0 (2026-12-04)

- The first version: `FusionCacheTenantBackend` and `UseFusionTenantCache` (D413).

## MsgHatch.Caching.Hybrid

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.
- A trimmed publish gives the warning IL2104 for `Microsoft.Extensions.Caching.Hybrid`, because the default JSON serializer of HybridCache uses reflection (D402). The setup method adds its own serializer for the entries of the package, so the entries do not use the default serializer.

### 0.17.1 (2026-12-04)

- Breaking: `HybridCacheTenantEntry` is now `HybridCacheTenantListEntry`, and the backend implements the new member names `TryGetTenantListAsync` and `SetTenantListAsync` of `ITenantCacheBackend`.

### 0.17.0 (2026-12-04)

- The first version: `HybridCacheTenantBackend` and `UseHybridTenantCache` (D413).

## MsgHatch.Channels.Broker.AmazonSns

### 0.20.0 (2026-12-05)

- Breaking: credentials that AWS refuses give `Errors.Unauthenticated` (D440) and the Critical record 2311 with the error code of AWS, in place of `Errors.Exception` and no record (D446, D450). The codes are `InvalidClientTokenId`, `UnrecognizedClientException`, `SignatureDoesNotMatch`, `InvalidSignatureException`, `IncompleteSignature`, `MissingAuthenticationToken`, `MissingAuthenticationTokenException`, `ExpiredToken`, and `ExpiredTokenException`, and the exception `InvalidSecurityException`. The type is transient, so the messages stay pending, and the channel goes down after `ErrorThreshold` errors (D86). The public API does not change.
- Breaking: each other AWS error with the status 401 or 403, for example `AccessDenied`, `AccessDeniedException`, `NotAuthorized`, or `OptInRequired`, gives `Errors.Unavailable` and the Critical record 2310, as a missing topic and `AuthorizationErrorException` do (D447). The reason of the record is the AWS error code. Before, these errors gave `Errors.Exception` and no record.
- Breaking: a credential source of the AWS SDK that gives no credentials gives `Errors.CredentialsUnavailable` (D440) and the Critical record 2312 with the name of the exception type, in place of `Errors.Exception` and no record (D449, D450). This is each `AmazonClientException`, for example the default credential chain with no credentials or a missing profile (`ProfileNotFoundException`), and `ProcessAWSCredentialException`, `FederatedAuthenticationFailureException`, and `FederatedAuthenticationCancelledException`. No request reaches AWS. The message of the error and of the record never holds the text of the exception, because it names profiles and files of the machine.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.

### 0.17.2 (2026-12-04)

- The SNS client that the setup registers sets `MaxErrorRetry` to 0, so the AWS SDK makes no retry, as the SES client does (D414). Before, the SDK default was 2, so one try of the outbox sent up to 3 requests. A retry of the SDK after a timeout could publish a message a second time, the history showed one try, and the down state of the channel came later. A client that the host registers keeps its own settings.

### 0.16.1 (2026-12-03)

- A payload that the serializer cannot write, with a `JsonException` or a `NotSupportedException`, gives `Errors.Rejected`, as on Wolverine, so the dispatcher does not try it again (G-8). Before, it gave `Errors.Exception`.

### 0.16.0 (2026-12-02)

- Breaking: `AmazonSnsOptionsValidator` is internal, because only `UseAmazonSnsBroker` builds it (D380). The setup validates the options at the start, as before.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constant `AmazonSnsOptions.SectionName` is removed. `AmazonSnsOptions.SectionKey` is `AmazonSns`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:AmazonSns`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting. The error of a missing region names the bound section.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.6.0 (2026-11-25)

- Breaking: the package id is `MsgHatch.Channels.Broker.AmazonSns`, not `MsgHatch.Broker.AmazonSns`. Each namespace starts with `MsgHatch.Channels.Broker.AmazonSns`, not `MsgHatch.Broker.AmazonSns`. The class names and the setup methods do not change, so a host changes only its package reference and its `using` directives.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `AWSSDK.SimpleNotificationService` within the major 4 at the time of the pack, not on 4.0.100.22. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the Amazon SNS broker client with `UseAmazonSnsBroker`, a topic for each registration or one default topic, and a rate limit error with the wait that SNS asks for.

## MsgHatch.Channels.Broker.Wolverine

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D401). WolverineFx 6 supports native AOT with the handler code that the host writes at build time and `TypeLoadMode.Static`, and its assemblies have the metadata `IsTrimmable` and `IsAotCompatible`. So the trim and AOT analyzers check the code of the package in each build, and each warning is an error. The API does not change.

### 0.16.0 (2026-12-02)

- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.6.0 (2026-11-25)

- Breaking: the package id is `MsgHatch.Channels.Broker.Wolverine`, not `MsgHatch.Broker.Wolverine`. Each namespace starts with `MsgHatch.Channels.Broker.Wolverine`, not `MsgHatch.Broker.Wolverine`. The class names and the setup methods do not change, so a host changes only its package reference and its `using` directives.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `WolverineFx` within the major 6 at the time of the pack, not on 6.61.0. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the Wolverine broker client with `UseWolverineBroker`.

## MsgHatch.Channels.Broker

### 0.22.0 (2026-12-05)

- `WithBrokerHealthCheck` adds the health check of the broker channel, with the options of its channel check (D432).

### 0.19.0 (2026-12-04)

- The type parameter `TClient` of `UseBrokerClient<TClient>` has the attribute `DynamicallyAccessedMembers(PublicConstructors)`, so a trimmed host keeps the public constructors of the client (D399). The package sets `IsAotCompatible`, so the trim and AOT analyzers check its code in each build. The API does not change. A host that runs the trim analyzer and gives its own type parameter to `UseBrokerClient` gets IL2091, and adds the same attribute to its type parameter.

### 0.17.1 (2026-12-04)

- The publish events of the logging wrapper (2300, 2301) hold the `Tenant` of the outgoing message, beside its id (D37).

### 0.16.0 (2026-12-02)

- Breaking: `BrokerComposer`, `BrokerTransport`, and `BrokerChannelSettingsValidator` are internal, because only the setup methods build them (D380). `AsBroker` and `UseBrokerClient` register them, as before.
- Breaking: the settings of a broker route have at most 10 headers. A header name has at most 256 characters, and a header value is not null and has at most 1,024 characters. Other settings give `ValidationFailed` (D385). On Amazon SNS, the library headers count against the same 10 message attributes.
- `BrokerChannelSettings`, `BrokerEnvelope<TPayload>`, and `BrokerPublish` compare the items of their lists and dictionaries in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, they compared the lists by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.6.0 (2026-11-25)

- Breaking: the package id is `MsgHatch.Channels.Broker`, not `MsgHatch.Broker`. Each namespace starts with `MsgHatch.Channels.Broker`, not `MsgHatch.Broker`. The class names and the setup methods do not change, so a host changes only its package reference and its `using` directives.

### 0.1.0 (2026-11-22)

- The first version: the broker channel, the broker composer, the broker transport, and `IBrokerClient` with `UseBrokerClient`.

## MsgHatch.Channels.Email.AmazonSes

### 0.20.0 (2026-12-05)

- Breaking: credentials that AWS refuses give `Errors.Unauthenticated` (D440) and the Critical record 2101 with the error code of AWS, in place of `Errors.Unavailable` and the record 2100 (D446, D450). The codes are `UnrecognizedClientException`, `InvalidClientTokenId`, `SignatureDoesNotMatch`, `InvalidSignatureException`, `IncompleteSignature`, `MissingAuthenticationToken`, `MissingAuthenticationTokenException`, `ExpiredToken`, and `ExpiredTokenException`. The type is transient, so the messages stay pending, and the channel goes down after `ErrorThreshold` errors, as before. The public API does not change.
- Breaking: an AWS error with the status 401, for example `NotAuthorized`, gives the error of the account: the Critical record 2100 with the error code of AWS, and `Errors.Unavailable`, as a 403 does (D447). Before, it gave `Errors.Exception` and no record.
- Breaking: a credential source of the AWS SDK that gives no credentials gives `Errors.CredentialsUnavailable` (D440) and the Critical record 2102 with the name of the exception type, in place of `Errors.Exception` and no record (D449, D450). This is each `AmazonClientException`, for example the default credential chain with no credentials or a missing profile (`ProfileNotFoundException`), and `ProcessAWSCredentialException`, `FederatedAuthenticationFailureException`, and `FederatedAuthenticationCancelledException`. No request reaches AWS. The message of the error and of the record never holds the text of the exception, because it names profiles and files of the machine.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change. The rule `MaxLength(100)` of `SenderName` suppresses the trim warning IL2026 of the attribute, because the source-generated validator checks the rule with no reflection. A name of more than 100 characters still fails the startup validation.

### 0.16.1 (2026-12-03)

- A 403 of SES gives the error of the account: the Critical record 2100 with the error code of AWS, for example `AccessDeniedException`, and `Errors.Unavailable`, so the channel goes down until the health check passes (G-3). Before, a 403 gave `Errors.Exception`. The README names the IAM actions `ses:SendEmail` and `ses:GetAccount`: with no `ses:GetAccount`, the health check fails, and the channel stays down.
- The SES client that the setup registers sets `MaxErrorRetry` to 0, so the AWS SDK makes no retry (G-12). Before, a retry of the SDK after a timeout could send an email that SES accepted a second time. The outbox still tries a failed send again.
- The client builds the sender address of the options at the first email, and then keeps it (G-17). Before, it built the address for each email.

### 0.16.0 (2026-12-02)

- Breaking: `AmazonSesOptionsValidator` is internal, because only `UseAmazonSes` builds it (D380). The setup validates the options at the start, as before.
- Breaking: A `SenderName` with a control character fails the startup validation, because it can start another header. A sender name with one of the characters `,;<>()[]:`, a double quote, or a backslash is sent in double quotes (D385).
- The client reads the name and the address of each `EmailAddress` of an email with no new parse (D389).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- The client sends each address of the list `EmailMessage.To`, and the addresses of `EmailMessage.ReplyTo` as `ReplyToAddresses` (D353).
- Each address of an email, and the sender address of the email, can be `Name <address>`. A display name with letters outside 7-bit ASCII goes to SES in the encoded-word syntax of RFC 2047, and a domain with such letters in Punycode (D355). Before, only the sender name of the options was encoded.

### 0.8.0 (2026-11-26)

- Breaking: the constant `AmazonSesOptions.SectionName` is removed. `AmazonSesOptions.SectionKey` is `AmazonSes`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:AmazonSes`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting. The error of a missing region names the bound section.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.6.0 (2026-11-25)

- Breaking: the package id is `MsgHatch.Channels.Email.AmazonSes`, not `MsgHatch.Email.AmazonSES`. Each namespace starts with `MsgHatch.Channels.Email.AmazonSes`, not `MsgHatch.Email.AmazonSES`. The class names and the setup methods do not change, so a host changes only its package reference and its `using` directives.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `AWSSDK.SimpleEmailV2` within the major 4 at the time of the pack, not on 4.0.106.7. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the Amazon SES email client with `UseAmazonSes`. A throttle error of SES gives a rate limit error with the wait that SES asks for.

## MsgHatch.Channels.Email.Resend

### 0.20.0 (2026-12-05)

- Breaking: an error of the API key gives `Errors.Unauthenticated` (D440), in place of `Errors.Unavailable` (D448). A send gives it for each 401, and for a 403 `restricted_api_key` or `suspended_api_key`, with the Critical event 3000 as before. The health check gives it for a 401 other than `restricted_api_key`, for a 400 `validation_error`, and for a 403 `restricted_api_key` or `suspended_api_key`, with no event as before. A 401 `restricted_api_key` of the health check stays a success, because it comes from a valid key that can only send. The type is transient, so the messages stay pending, and the channel goes down after `ErrorThreshold` errors, as before. The public API does not change.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change. The rule `MaxLength(100)` of `SenderName` suppresses the trim warning IL2026 of the attribute, because the source-generated validator checks the rule with no reflection. A name of more than 100 characters still fails the startup validation.

### 0.17.1 (2026-12-04)

- The Critical event 3000 of an error of the API key holds the HTTP `Status` and the error name as `Reason`, which is null when Resend gives no name. The event no longer makes a text of the status, so it allocates no string.

### 0.16.0 (2026-12-02)

- Breaking: `ResendOptionsValidator` is internal, because only `UseResend` builds it (D380). The setup validates the options at the start, as before.
- Breaking: A `SenderName` with a control character fails the startup validation, because it can start another header. A sender name with one of the characters `,;<>()[]:`, a double quote, or a backslash is sent in double quotes (D385).
- The client sends the text of each `EmailAddress` of an email, which `ToString` gives (D389).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- The client sends each address of the list `EmailMessage.To` in `to`, and the addresses of `EmailMessage.ReplyTo` in `reply_to` (D353). Resend accepts at most 50 addresses in `to`.

### 0.8.0 (2026-11-26)

- Breaking: the constant `ResendOptions.SectionName` is removed. `ResendOptions.SectionKey` is `Resend`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:Resend`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.6.0 (2026-11-25)

- Breaking: the package id is `MsgHatch.Channels.Email.Resend`, not `MsgHatch.Email.Resend`. Each namespace starts with `MsgHatch.Channels.Email.Resend`, not `MsgHatch.Email.Resend`. The class names and the setup methods do not change, so a host changes only its package reference and its `using` directives.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.Extensions.Http` within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the Resend email client with `UseResend`, with an idempotency key for each send.

## MsgHatch.Channels.Email.Smtp

### 0.24.1 (2026-12-05)

- The dispose of the connection pool sends QUIT to the idle connections at the same time, and waits at most 2 seconds in total (D466). Before, it sent QUIT to one connection after another, and waited up to `Timeout` for each reply. A cancelled QUIT counts as a failed QUIT, and the connection still closes.

### 0.18.0 (2026-12-04)

- The first version: the SMTP email client with `UseSmtp`, on MailKit 5 (D403). It has three TLS modes with no fallback to plain text (D404), a pin of the certificate of the server (D405), a login with a user name and a password or with an OAuth2 access token of `ISmtpAccessTokenSource` and `UseSmtp<TTokenSource>` (D408), a pool of the connections with `MaxConnections` and `IdleTimeout`, with one more try on a new connection when the server closed an idle connection, and QUIT at the sync and the async dispose (D406), the error mapping of D407 with the error types `Unauthenticated` and `CredentialsUnavailable` of D440 and the Critical events 3500, 3501, and 3502, the Message-ID of the outgoing message, and the reply of the server in `PublishReceipt.ProviderResponse` (D409). The package sets `IsAotCompatible` (D411).

## MsgHatch.Channels.Email

### 0.22.0 (2026-12-05)

- `WithEmailHealthCheck` adds the health check of the email channel, with the options of its channel check (D432).

### 0.19.0 (2026-12-04)

- The type parameter `TClient` of `UseEmailClient<TClient>` has the attribute `DynamicallyAccessedMembers(PublicConstructors)`, so a trimmed host keeps the public constructors of the client (D399). The package sets `IsAotCompatible`, so the trim and AOT analyzers check its code in each build. The API does not change. A host that runs the trim analyzer and gives its own type parameter to `UseEmailClient` gets IL2091, and adds the same attribute to its type parameter.

### 0.16.1 (2026-12-03)

- The README says that the composer needs the ICU culture data of .NET, so a host does not set `InvariantGlobalization` (G-15).
- The composer writes the rendered subject on one line: each line break becomes a space, and the subject loses the white space at its start and its end (G-1). Before, the final line break that an editor adds to a subject file, or a line break of a payload value, went into the subject.

### 0.16.0 (2026-12-02)

- Breaking: `EmailComposer`, `EmailTransport`, `EmailChannelSettingsValidator`, and `EmailSenderOptionsValidator` are internal, because only the setup methods build them (D380). `AsEmail` and `UseEmailClient` register them, as before.
- Breaking: the addresses of `EmailMessage` (`From`, `To`, `Cc`, `Bcc`, and `ReplyTo`) and of `EmailChannelSettings` (`To`, `Cc`, `Bcc`, and `ReplyTo`) are `EmailAddress` values in place of strings (D389). `EmailAddress.Create(text)` reads a text with the rules of D355, and also refuses a display name with `"` or `\`. The JSON of an address is its text, so the stored JSON and the envelope version 1 do not change. `EmailChannelSettings` implements `IAddressListSettings` explicitly with the text of each address.
- The settings validator refuses a null item of a list. The form of each address is checked when the `EmailAddress` is made.
- A `RedirectTo` of the test delivery that is not an email address gives `ValidationFailed` for the send of an email (D389).
- `EmailMessage` and `EmailChannelSettings` compare the items of their lists and dictionaries in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, they compared the lists by reference. `EmailChannelSettings` compared the items before, with hand-written code. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- Breaking: `EmailMessage.To` is the list of the recipient addresses, `IReadOnlyList<string>`, not one string (D353). A host that builds an `EmailMessage` gives `[address]`. The envelope keeps the content version 1 with no upgrade, so an email that an earlier version stored in the outbox does not read: send or delete the pending emails before the update.
- `EmailMessage.ReplyTo`, a nullable list of the addresses of a reply, at the end of the record. Each address of an email is the address only, or `Name <address>` (D355).
- The redirect of a test message sends to the one redirect address with no copies, and keeps the Reply-To addresses.
- Breaking: `EmailChannelSettings` has the nullable lists `To`, `Cc`, `Bcc`, and `ReplyTo` at the end, and implements `IAddressListSettings` (D351). The settings keep the version 1. Two settings are equal when their lists are equal in the same order. The composer sends to the address of the route and then to `To`, with `Cc`, `Bcc`, and `ReplyTo`.
- `EmailSenderOptions` with `From` and `ReplyTo` for each email registration, with the sections `EmailSender` and `EmailSender:{name}` (D354). Breaking: both `AsEmail` overloads have the new optional parameter `sender`, and the constructor of `EmailComposer` has the new optional parameter `sender`. A caller compiled against 0.12.0 must compile again, and its source does not change.
- The settings validator and the composer check each address with the rules of D355: a display name has no `@`, and a display name with a comma or a semicolon is in double quotes. A bad address from the directory fails only its route.
- The error of a bad address names its list, its position, and its rule, and the composer adds the source of the addresses and the target of the route. No error names an address.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.6.0 (2026-11-25)

- Breaking: the package id is `MsgHatch.Channels.Email`, not `MsgHatch.Email`. Each namespace starts with `MsgHatch.Channels.Email`, not `MsgHatch.Email`. The class names and the setup methods do not change, so a host changes only its package reference and its `using` directives.

### 0.1.0 (2026-11-22)

- The first version: the email channel, the email composer on the template library, the email transport, and `IEmailClient` with `UseEmailClient`.

## MsgHatch.Channels.SignalR

### 0.22.0 (2026-12-05)

- `WithSignalRHealthCheck` adds the health check of the SignalR channel, with the options of its channel check (D432).

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.

### 0.16.0 (2026-12-02)

- Breaking: `SignalRComposer` and `SignalRChannelSettingsValidator` are internal, because only the setup methods build them (D380). `AsSignalR` and `UseSignalR` register them, as before. `SignalRTransport<THub>` stays public, because a host names it in `AddExceptionClassifier` (D141).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.6.0 (2026-11-25)

- Breaking: the package id is `MsgHatch.Channels.SignalR`, not `MsgHatch.SignalR`. Each namespace starts with `MsgHatch.Channels.SignalR`, not `MsgHatch.SignalR`. The class names and the setup methods do not change, so a host changes only its package reference and its `using` directives.

### 0.2.0 (2026-11-23)

- The transport sends a message with the target kind `Tenant` to the group of the tenant of the message, which `SignalRGroups.ForTenant` gives: `msghatch:tenant:{TenantId}`, or `msghatch:all` with no tenant. A tenant target with an id gives `Errors.ValidationFailed`.

### 0.1.0 (2026-11-22)

- The first version: the SignalR channel, the SignalR composer, and the transport through a hub of the host with `UseSignalR<THub>`.

## MsgHatch.Data.EFCore.MySql

### 0.19.0 (2026-12-04)

- `UseEntityFrameworkMySqlStores` has `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because EF Core is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.

### 0.17.0 (2026-12-04)

- The new migration `AddTenantEntry` creates the table `MsgHatchTenantEntry` of the tenant registry (D391), and `MigrateMsgHatchAsync` applies it. With `RequireCurrentSchema`, a host fails at its start until the migration is applied.

### 0.16.1 (2026-12-03)

- The parameter `connectionString` of the setup methods tells that it is the connection string of the store contexts, and that it names the MySQL database of the context of the host (E-10).

### 0.16.0 (2026-12-02)

- The README uses the synchronous `ScriptMsgHatchMigrations` of `MsgHatch.Data.EFCore` 0.16.0 (D379).
- `UseEntityFrameworkMySqlStores` and `UseEntityFrameworkMySqlStores<TContext>` take the optional hook `Action<MySqlDbContextOptionsBuilder>` for the MySQL options, for example a retry on a transient failure, as the SQL Server and PostgreSQL setups do (D385).
- The new migration `QueryIndexes` adds the indexes `IX_Inbox_Purge`, `IX_Outbox_Purge`, and `IX_Outbox_Pending`, and `MigrateMsgHatchAsync` applies it (D385).
- The new migration `FlagsAsNumber` drops the indexes `IX_Inbox_Flags` and `IX_Outbox_Flags`, changes the column `Flags` of the inbox and the outbox to `bigint`, and turns the text `Test` into 1 and each other text into 0 (D375). Its `Down` turns the numbers back into text, and creates the indexes again. `MigrateMsgHatchAsync` applies it.

### 0.9.0 (2026-11-26)

- `UseEntityFrameworkMySqlStores<TContext>` selects the stores with the inbox in the transaction of the context `TContext` of the host (D331, D332). The context gets the dialect of MySQL and the MsgHatch options of the store contexts.
- `MySqlStoreDialect.CustomizeEntity` makes each text of a fixed length `varchar` on the inbox table in a context of the host (D331). The tables of `MsgHatchDbContext` do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.7.0 (2026-11-25)

- The first version: `UseEntityFrameworkMySqlStores`, the dialect `MySqlStoreDialect` with the collation `utf8mb4_bin` and the tables with the prefix `MsgHatch`, and the migrations of `MsgHatchDbContext` for MySQL.

## MsgHatch.Data.EFCore.PostgreSql

### 0.24.1 (2026-12-05)

- `DisposeAsync` of the PostgreSQL signal writes the waiting notifications for at most 2 seconds before the writer stops, while the listen stops at once (D467). Before, the dispose stopped the writer first, so the notification of the release at the stop could be lost.
- The connection of the writes of the signal gets the `Timeout` of 5 seconds of D461 when the connection string sets none, as the listening connection does (D467). The setup with an `NpgsqlDataSource` keeps the `Timeout` of the data source.

### 0.23.0 (2026-12-05)

- The listening connection of the PostgreSQL signal gets a `Timeout` of 5 seconds when the connection string sets none (D461). Npgsql does not cancel a connect that waits for the answer to its SSL request, so before, a stop of the host waited up to 15 seconds for a server that takes the connection and never answers. A `Timeout` in the connection string, and the `Timeout` of a data source of the host, stay.

### 0.19.0 (2026-12-04)

- `UseEntityFrameworkPostgreSqlStores` and `UsePostgreSqlDispatchSignal` have `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because EF Core is not trim-safe. The signal needs the EF Core stores on PostgreSQL, so it has the attributes too. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.

### 0.17.0 (2026-12-04)

- The new migration `AddTenantEntry` creates the table `TenantEntry` of the tenant registry (D391), and `MigrateMsgHatchAsync` applies it. With `RequireCurrentSchema`, a host fails at its start until the migration is applied.

### 0.16.1 (2026-12-03)

- The PostgreSQL signal implements `IAsyncDisposable`: `DisposeAsync` stops the listening connection and the writer, and returns when both ended (F-13). Before, the dispose only cancelled. `Dispose` still only cancels, for a container that disposes synchronously.
- A wait of the signal that is open at its dispose, or that starts after it, returns `Errors.Unavailable`, as a wait of the RabbitMQ signal does. Before, such a wait ended only when its own token cancelled.
- The parameter `connectionString` of the setup methods tells that it is the connection string of the store contexts, and that it names the PostgreSQL database of the context of the host (E-10).
- The signal opens no connection when its writer wakes and finds no topic to write (E-14).

### 0.16.0 (2026-12-02)

- The README uses the synchronous `ScriptMsgHatchMigrations` of `MsgHatch.Data.EFCore` 0.16.0 (D379).
- Breaking: `PostgreSqlDispatchSignal` is internal, because only `UsePostgreSqlDispatchSignal` builds it (D380). A host selects the signal with `UsePostgreSqlDispatchSignal`, as before.
- The new migration `QueryIndexes` adds the indexes `IX_Inbox_Purge`, `IX_Outbox_Purge`, and `IX_Outbox_Pending`, and `MigrateMsgHatchAsync` applies it (D385).
- `UsePostgreSqlDispatchSignal(dataSource)` takes an `NpgsqlDataSource` of the host, for example one with a password provider. A data source with multiplexing throws `ArgumentException` (D385).
- The new migration `FlagsAsNumber` drops the indexes `IX_Inbox_Flags` and `IX_Outbox_Flags`, changes the column `Flags` of the inbox and the outbox to `bigint`, and turns the text `Test` into 1 and each other text into 0 (D375). Its `Down` turns the numbers back into text, and creates the indexes again. `MigrateMsgHatchAsync` applies it.

### 0.10.0 (2026-11-27)

- `PostgreSqlDispatchSignal` and `UsePostgreSqlDispatchSignal` wake the dispatch loops of the hosts on one database through `LISTEN` and `NOTIFY` (D334). The setup uses the connection string of the store contexts, and requires `EnablePolling` true. The listening connection has a keepalive of 30 seconds, unless the connection string sets one.

### 0.9.0 (2026-11-26)

- `UseEntityFrameworkPostgreSqlStores<TContext>` selects the stores with the inbox in the transaction of the context `TContext` of the host (D331, D332). The context gets the dialect of PostgreSQL and the MsgHatch options of the store contexts.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.5.0 (2026-11-24)

- Breaking: each JSON column is `json`, not `text`, so a write of invalid JSON fails. A JSON column has no collation. The option `JsonColumnType` selects another type, for example `jsonb`.
- Breaking: the dialect gives `Errors.Rejected` for a missing permission or a failed login, and `Errors.ValidationFailed` for a missing table or column and for a value that is too long, not `Errors.Unavailable`. So the dispatcher does not retry these errors.
- Breaking: the tables, the indexes, and the history table drop the prefix `MsgHatch`, because the schema of the options keeps them apart from the tables of the host: `Inbox`, `Outbox`, `ChannelState`, `ChannelEntry`, `MessageTypeEntry`, `IX_Outbox_Due`, and `__StoreMigrations`. The SQLite and MongoDB stores keep the prefix. The `Initial` migration of the package creates the new names.

### 0.4.0 (2026-11-24)

- The first version: `UseEntityFrameworkPostgreSqlStores`, the dialect `PostgreSqlStoreDialect` with the claim with `SKIP LOCKED` and the collation `C`, and the migrations of `MsgHatchDbContext` for PostgreSQL.

## MsgHatch.Data.EFCore.SqlServer

### 0.19.0 (2026-12-04)

- `UseEntityFrameworkSqlServerStores` has `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because EF Core is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.

### 0.17.0 (2026-12-04)

- The new migration `AddTenantEntry` creates the table `TenantEntry` of the tenant registry (D391), and `MigrateMsgHatchAsync` applies it. With `RequireCurrentSchema`, a host fails at its start until the migration is applied.

### 0.16.1 (2026-12-03)

- The parameter `connectionString` of the setup methods tells that it is the connection string of the store contexts, and that it names the SQL Server database of the context of the host (E-10).

### 0.16.0 (2026-12-02)

- The README uses the synchronous `ScriptMsgHatchMigrations` of `MsgHatch.Data.EFCore` 0.16.0 (D379).
- The new migration `QueryIndexes` adds the indexes `IX_Inbox_Purge`, `IX_Outbox_Purge`, and `IX_Outbox_Pending`, and `MigrateMsgHatchAsync` applies it (D385).
- The new migration `FlagsAsNumber` drops the indexes `IX_Inbox_Flags` and `IX_Outbox_Flags`, changes the column `Flags` of the inbox and the outbox to `bigint`, and turns the text `Test` into 1 and each other text into 0 (D375). Its `Down` turns the numbers back into text, and creates the indexes again. `MigrateMsgHatchAsync` applies it.

### 0.9.0 (2026-11-26)

- `UseEntityFrameworkSqlServerStores<TContext>` selects the stores with the inbox in the transaction of the context `TContext` of the host (D331, D332). The context gets the dialect of SQL Server and the MsgHatch options of the store contexts.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.5.0 (2026-11-24)

- The option `JsonColumnType = "json"` gives the JSON columns the type `json` of SQL Server 2025 and Azure SQL. With no option, they stay `nvarchar(max)`. Breaking: a JSON column has no collation.
- Breaking: the dialect gives `Errors.Rejected` for a missing permission or a failed login, and `Errors.ValidationFailed` for a missing table or column and for a value that is too long, not `Errors.Unavailable`. So the dispatcher does not retry these errors.
- Breaking: the tables, the indexes, and the history table drop the prefix `MsgHatch`, because the schema of the options keeps them apart from the tables of the host: `Inbox`, `Outbox`, `ChannelState`, `ChannelEntry`, `MessageTypeEntry`, `IX_Outbox_Due`, and `__StoreMigrations`. The SQLite and MongoDB stores keep the prefix. The `Initial` migration of the package creates the new names.

### 0.3.0 (2026-11-24)

- The first version: `UseEntityFrameworkSqlServerStores`, the dialect `SqlServerStoreDialect` with the claim with `READPAST` and the collation `Latin1_General_100_BIN2`, and the migrations of `MsgHatchDbContext` for SQL Server.

## MsgHatch.Data.EFCore

### 0.24.2 (2026-12-05)

- An exception of the notify after the save or the commit of the host no longer leaves the save or the commit, and gives the event 2700 with the exception (D469). Before, it left `SaveChangesAsync` or the commit after the database held the change, and after a sync save or commit it ended as an unobserved task exception with no log.

### 0.24.0 (2026-12-05)

- The inbox store and the outbox store implement `ReleaseAsync`: they release a claimed message that the same claim still has (D457), with no change of the stored format or the schema. One `ExecuteUpdate` releases the messages of one lease end, and for the inbox of one tenant (D462).

### 0.22.0 (2026-12-05)

- The inbox store and the outbox store implement `CheckHealthAsync` with a read of the storage that changes no message (D441).

### 0.19.0 (2026-12-04)

- `UseEntityFrameworkStores`, `MigrateMsgHatchAsync`, `ScriptMsgHatchMigrations`, `MapMsgHatchInbox`, and `UseEntityFrameworkStoreDialect` have `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because EF Core is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.

### 0.18.0 (2026-12-04)

- Each publish try in the JSON column `Tries` has `providerResponse`, the text of the reply of the provider for a success, or null (D409). A try of an earlier version with no `providerResponse` reads as null. The column does not change, so the provider packages need no migration.

### 0.17.0 (2026-12-04)

- `UseEntityFrameworkStores` registers `EntityFrameworkTenantRegistryStore`, the tenant registry of D391, on the table `TenantEntry`, `MsgHatchTenantEntry` on MySQL. The key `Tenant` has at most 256 characters and the collation of the options, and a lookup reads one row by the key. With `UseStoredTenants` of `MsgHatch.Domain`, the tenants of the table are the tenant source. A host with its own migrations of `MsgHatchDbContext` adds a migration for the new table.

### 0.16.1 (2026-12-03)

- The batch add of the outbox detaches each row after its save, so each save detects the changes of one row (E-2). A batch of 3,000 messages on SQLite takes about 0.8 s, and no longer about 5 s.
- A cancel of the token gives `Errors.OperationCancelled` also when the provider reports it as a database exception, as SqlClient does with the number 0 (E-4). So the stop of a host no longer gives store failures.
- A timeout of the connection pool, an `InvalidOperationException` with no inner exception, gives `Errors.Unavailable` (E-5). Before, the exception left the store.
- The add of a received message to the context of the host gives `Errors.NotFound` for a model with no inbox, and no longer throws (E-16). It runs no `DetectChanges` of the change tracker of the host.
- A read of a row checks its JSON texts with a `Utf8JsonReader`, and builds no `JsonDocument` (E-13).
- The summary of `MsgHatchDbContext` tells that a provider package ships the migrations of the context, and that `MigrateMsgHatchAsync` applies them (E-10).
- An `InvalidOperationException` of the execution strategy of a provider with a `DbUpdateException` inside, as Npgsql gives for a serialization failure in a save, gives `Errors.Unavailable`. Before, the exception left the store.

### 0.16.0 (2026-12-02)

- The inbox store completes or fails a received message only when its stored lease end equals the lease end of the claimed message, and else gives `Errors.Conflict` (D373). So a late result after a lost lease no longer changes the message of a second claim.
- Breaking: `ScriptMsgHatchMigrations` is synchronous and takes no token, in place of `ScriptMsgHatchMigrationsAsync`, and `MigrateMsgHatchAsync` returns `ValueTask` (D379).
- Breaking: `EntityFrameworkStoreOptionsValidator` is internal, because only the setup methods build it (D380). The setup validates the options at the start, as before.
- The model has the new indexes `IX_Inbox_Purge` and `IX_Outbox_Purge` for the purge, and `IX_Outbox_Pending` for the pending count of all tenants (D385). A host with migrations of its own, or with the inbox in its context through `MapMsgHatchInbox`, adds a migration.
- Breaking: `RequireCurrentSchema` is true by default, so the start of a host whose schema is behind fails, with the names of the context and the migration (D385). A tool that applies the migrations sets it to false.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.
- Breaking: The column `Flags` of the inbox and the outbox is a 64-bit integer, and a query finds a test message by its bit (D375). A bit test cannot seek in an index, so the model has no index on `Flags` alone. The migration `FlagsAsNumber` of each provider package changes the column, and drops the indexes `IX_Inbox_Flags` and `IX_Outbox_Flags`. A host with migrations of its own adds a migration that does the same, and turns the text `Test` into 1 and each other text into 0.

### 0.9.0 (2026-11-26)

- `UseEntityFrameworkStores<TContext>` selects the stores with the inbox in the transaction of the context `TContext` of the host (D331, D332). `AcceptAsync` adds the inbox row to the scoped context, and the save of the host writes it. The startup validation checks the context. `EntityFrameworkInboxStore.For(TenantKey, DbContext)` gives the tenant store of this mode.
- The generic setup method adds an interceptor to the context of the host, which wakes the inbox loop after the commit of a save with an inbox row (D333). A notify error logs the Warning 2700.
- `MapMsgHatchInbox`, an extension method of `ModelBuilder`, maps the inbox table of the stores in a context of the host, with the table, the columns, the key, and the indexes of `MsgHatchDbContext` (D331). The migrations of the host never contain the table, and the other tables and the conventions of the host do not change.
- `IEntityFrameworkStoreDialect` has the default method `CustomizeEntity`, which changes the inbox table in a context of the host for one provider. The default does nothing, so a dialect of a host still compiles.

### 0.8.0 (2026-11-26)

- Breaking: the constant `EntityFrameworkStoreOptions.SectionName` is removed. `EntityFrameworkStoreOptions.SectionKey` is `EntityFramework`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:EntityFramework`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.7.0 (2026-11-25)

- The new package `MsgHatch.Data.EFCore.MySql` ships the dialect and the migrations for MySQL.
- `IEntityFrameworkStoreDialect` gets the default property `HasSchemas`, which gives true. With false, each table and each history table gets the prefix `MsgHatch` and no schema, for example `MsgHatchOutbox` and `__MsgHatchStoreMigrations`, and the startup validation fails when the option `Schema` is not the default `msghatch`.
- A retry of a failed message and the start of a channel check also work on MySQL. The retry sets the new try limit before the status, because MySQL applies the assignments of an `UPDATE` from left to right. The channel check reads the latest version first, because MySQL refuses a subquery on the table of an `UPDATE` (error 1093).

### 0.5.0 (2026-11-24)

- Breaking: the JSON columns get the type of the new option `JsonColumnType`, or else the new default property `JsonColumnType` of `IEntityFrameworkStoreDialect`, or else the text type of the provider. A JSON column has no collation. `EntityFrameworkStoreMigration` and `EntityFrameworkStoreModelSnapshot` get the property `JsonColumnType`, which a migration of a provider package uses in place of the type of the design time.
- Breaking: `IEntityFrameworkStoreDialect` gets the default method `ErrorTypeOf`. The stores ask the classifiers `IExceptionClassifier<MsgHatchDbContext>` of the host, then the dialect, and then the built-in mapping. The constructors of the stores get the optional parameter `classifiers`, and the setup method gives them the registered classifiers.
- Breaking: the tables, the indexes, and the history table drop the prefix `MsgHatch`, because the schema of the options keeps them apart from the tables of the host: `Inbox`, `Outbox`, `ChannelState`, `ChannelEntry`, `MessageTypeEntry`, `IX_Outbox_Due`, and `__StoreMigrations`. The SQLite and MongoDB stores keep the prefix. A host with migrations of its own makes them again.
- Breaking: the API of a provider package moves into its own namespaces. `IEntityFrameworkStoreDialect`, `EntityFrameworkStoreDialectExtensions`, and `ClaimStatementNames` are in `MsgHatch.Data.EFCore.Providers`, and `EntityFrameworkStoreMigration` and `EntityFrameworkStoreModelSnapshot` are in `MsgHatch.Data.EFCore.Migrations`. A host that uses only the stores, the options, and `MsgHatchDbContext` needs no change.

### 0.4.0 (2026-11-24)

- The new package `MsgHatch.Data.EFCore.PostgreSql` ships the dialect and the migrations for PostgreSQL. This package does not change.

### 0.3.0 (2026-11-24)

- Breaking: the schema changes. Each message table gets the columns `ClaimToken` and `ClaimedDueAtUtc`. The due indexes have no filter: `IX_MsgHatchInbox_Due` is on `(Status, NextTryAtUtc, Sequence)`, and `IX_MsgHatchOutbox_Due` is on `(Channel, Status, NextTryAtUtc, Sequence)`. A host with its own migrations adds a migration of `MsgHatchDbContext`.
- Breaking: the package no longer gives the text columns the collation `Latin1_General_100_BIN2` on SQL Server. The collation comes from the new option `TextCollation`, or else from the dialect of a provider package, or else from the database.
- The stores run on each relational EF Core provider, for example SQLite. The claim, the adds, and the writes of the publish tries have no SQL text. The startup validation fails only for a provider that is not relational.
- The contract `IEntityFrameworkStoreDialect` of a provider package, with `ClaimStatementNames` and `UseEntityFrameworkStoreDialect`. The startup validation fails for a dialect of another provider.
- Each time gets the kind UTC also on a write, because a provider can refuse a time with no kind.
- The migration step: `MigrateMsgHatchAsync`, `ScriptMsgHatchMigrationsAsync`, the option `RequireCurrentSchema`, and the history table `__MsgHatchMigrations`. The new package `MsgHatch.Data.EFCore.SqlServer` ships the migrations for SQL Server.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.EntityFrameworkCore.Relational` within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the EF Core inbox, outbox, and registry settings stores with `UseEntityFrameworkStores`, with SQL Server as the provider.

## MsgHatch.Data.FileSystem

### 0.24.0 (2026-12-05)

- The inbox store and the outbox store implement `ReleaseAsync`: they release a claimed message that the same claim still has (D457), with no change of the stored format or the schema. The file of a released message moves from `claimed` to `pending`.

### 0.22.0 (2026-12-05)

- The inbox store and the outbox store implement `CheckHealthAsync` with a read of the storage that changes no message (D441).

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.

### 0.18.0 (2026-12-04)

- Each publish try in the file of an outgoing message has `providerResponse`, the text of the reply of the provider for a success, or null (D409). A try of an earlier version with no `providerResponse` reads as null, so the files keep their format version.

### 0.17.0 (2026-12-04)

- `UseFileStores` registers `FileSystemTenantRegistryStore`, the tenant registry of D391: one file `{RootPath}/registry/tenants/{escaped id}.json` for each tenant, with `schemaVersion` 1, written through a temporary file and a rename. The name of a file is the id escaped with `FileNames.Escape` (D359), so two ids that differ only in case are two files.

### 0.16.1 (2026-12-03)

- Each changed file goes to a temporary file in its folder, to the disk with `Flush(flushToDisk: true)`, and then a rename gives it its name: also a state row of a channel and a registry entry (D-5, D-6). So a crash leaves the old file or the new file whole. The temporary file has a short name, so a tenant of the inbox can have an escaped name of 184 characters, and not only of 147.
- `TryStartChannelCheckAsync` takes the lock file `states/check.lock` of the channel, and a change or a delete of a registry entry takes the lock file `registry/write.lock` (D-5). An instance of 0.16.0 does not take these locks, so stop each instance of 0.16.0 on the folder before the first instance of 0.16.1 starts.
- A query, a count, and a purge skip a message file that a claim renames or that another process holds open, and give the other messages, not `Unavailable` for the whole call (D-9). A claim leaves a file that a query holds open in `claimed` until the lease ends, and claims the other files (D-10).
- A purge and the lease write of a claim run while no other change of the store instance runs, so a race no longer lists a message two times (D-11).
- One counter of the store instance gives the sequence of each file name. So messages with the same due time are claimed in the order of their add, also when an add of another due time comes between them (D-12, D144).
- A message with an unknown `DeliveryStatus` throws `ArgumentOutOfRangeException`, and the store writes no file. Before, the file went to `pending` (D-17).
- The file and folder names of an id come from one string, with no string for each character (H-16). The names do not change.

### 0.16.0 (2026-12-02)

- The inbox store completes or fails a received message only when its stored lease end equals the lease end of the claimed message, and else gives `Errors.Conflict` (D373). So a late result after a lost lease no longer changes the message of a second claim.
- Each state row file and registry file has `schemaVersion` 1 as its first property. A file with no version is version 1, and a newer version gives `Errors.UnsupportedVersion` for a read and for a change (D376).
- Breaking: `FileStoreOptionsValidator` is internal, because only the setup methods build it (D380). The setup validates the options at the start, as before.
- Breaking: the folder of a channel in the outbox and the file of a registry entry have the escaped name of the channel or the message type, for example `^email` for `Email`, so `Email` and `email` never share a folder on Windows or macOS. The layout has no new format version, because no version of the package was published (D353, D385).
- A file or folder name of more than 255 characters, for example of a long tenant id, gives `ValidationFailed` and not `Unavailable`, so a sender does not try again (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.
- The error of a file that the store cannot read names the path of the file. A file with invalid JSON also gets the fix: correct the file, or move it out of the folder of the store. An access failure states that the user of the process must have read and write access to the folder of the store.

### 0.15.0 (2026-12-02)

- Fix: a get, a complete, a fail, a retry, or a cancel of an inbox message with no tenant could find the file of a tenant whose name is the id of that message. The store now takes only a file whose name has exactly the key after the time and the sequence.

### 0.13.0 (2026-12-02)

- Fix: on Windows, a change of the state of a channel, a claim, or a read of the channel states could give `Errors.Unavailable` with a sharing violation. The call read the newest state file while the rename of a parallel change still held that file. The store now opens a state file with a share of delete, so the read succeeds.

### 0.12.0 (2026-12-01)

- Breaking: an id in a file or folder name has each `.` as `%2E` (D359). So the tenant `..` cannot name the parent folder, and Windows cannot remove the final dot of a tenant such as `acme.`. A stored file of an id with a dot keeps its old name, so move it before the update.
- A failed rename of a new message file also deletes the marker of the message, so the next add stores the message. Before, the next add reported success and stored nothing.

### 0.8.0 (2026-11-26)

- Breaking: the constant `FileStoreOptions.SectionName` is removed. `FileStoreOptions.SectionKey` is `FileStores`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:FileStores`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.1 (2026-11-23)

- Fix: on Linux and macOS, two parallel changes of the state of one channel could both report success, and the second state row replaced the first. So the pause of an operator could be lost. A new state row now gets its name with a hard link, which fails when the row exists.

### 0.1.0 (2026-11-22)

- The first version: the JSON file inbox, outbox, and registry settings stores in one folder with `UseFileStores`.

## MsgHatch.Data.MongoDb

### 0.24.1 (2026-12-05)

- `DisposeAsync` of the MongoDB signal inserts the waiting notifications for at most 2 seconds before the writer stops, while the watch stops at once (D467). Before, the dispose stopped the writer first, so the notification of the release at the stop could be lost.
- At the stop, the signal closes the cursor of its watch in the background (D467). MongoDB.Driver waits up to 10 seconds for the kill of a cursor when the server does not answer, and this wait held `Dispose` and `DisposeAsync` for 10 seconds or more.

### 0.24.0 (2026-12-05)

- The inbox store and the outbox store implement `ReleaseAsync`: they release a claimed message that the same claim still has (D457), with no change of the stored format or the schema. One unordered bulk write releases the messages.

### 0.22.0 (2026-12-05)

- The inbox store and the outbox store implement `CheckHealthAsync` with a read of the storage that changes no message (D441).

### 0.19.0 (2026-12-04)

- `UseMongoDbStores` and `UseMongoDbDispatchSignal` have `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because the MongoDB driver is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.

### 0.18.0 (2026-12-04)

- Each publish try in the array `tries` has `providerResponse`, the text of the reply of the provider for a success, or null (D409). A cancel writes it as null. A try of an earlier version with no `providerResponse` reads as null, so the documents keep their format version.

### 0.17.0 (2026-12-04)

- `UseMongoDbStores` registers `MongoDbTenantRegistryStore`, the tenant registry of D391, in the collection `MsgHatchTenantEntry`, with the tenant id as `_id`. So a lookup of one tenant uses the index of `_id`. With `UseStoredTenants` of `MsgHatch.Domain`, the tenants of the collection are the tenant source.

### 0.16.1 (2026-12-03)

- The signal implements `IAsyncDisposable`: `DisposeAsync` stops the watch and the inserts, and returns when both ended, so no loop uses the client after the container disposed the signal (F-13). Before, the dispose only cancelled. `Dispose` still only cancels, for a container that disposes synchronously.
- A wait of the signal that is open at its dispose, or that starts after it, returns `Errors.Unavailable`, as a wait of the RabbitMQ signal does. Before, such a wait ended only when its own token cancelled.
- Each collection of the stores reads the primary and writes with the write concern `majority`, whatever the client of the host sets (F-1). Before, the collections used the settings of the client of the host, so a client with no acknowledged write broke the complete of a received message, and a client that reads a secondary could claim from an old state.
- `ConnectionString` is required only when the setup makes the `IMongoClient` (F-4). With a client of the host, the startup validation needs no connection string. With no client of the host, it also refuses a text that is not a MongoDB connection string.
- The signal adds a topic only for the name of the inbox topic or of the topic of a valid channel, as the RabbitMQ and PostgreSQL signals do (F-8). Before, each text in the field `topic` of `msghatch_signals` woke the waits of that name, and an outbox document with a channel name that is not valid ended the watch.
- The codes 13 (`Unauthorized`) and 18 (`AuthenticationFailed`) and a failed login give `Errors.Rejected`, and the code 121 (`DocumentValidationFailure`) gives `Errors.ValidationFailed`, so the dispatcher does not try them again (F-10). Before, they gave `Errors.Unavailable`. With the default settings of the driver, each failed login gives `Errors.Rejected`. With a `serverSelectionTimeoutMS` below the heartbeat interval of the driver, 10 seconds by default, a failed login after the first can come as the timeout of the server selection, which has no login error inside, so it gives `Errors.Unavailable`.
- The outbox claim reads no `tries` of a document, because the claim does not use the history of the tries (F-11).
- The README names MongoDB 5.0 as the minimum (F-10), and tells how a dropped collection gets its indexes again (F-9).

### 0.16.0 (2026-12-02)

- The inbox store completes or fails a received message only when its stored lease end equals the lease end of the claimed message, and else gives `Errors.Conflict` (D373). So a late result after a lost lease no longer changes the message of a second claim.
- Breaking: `MongoDbDispatchSignal` and `MongoDbStoreOptionsValidator` are internal, because only the setup methods build them (D380). A host selects the signal with `UseMongoDbDispatchSignal`, and the setup validates the options at the start, as before.
- Breaking: `QueryAsync` of the inbox store and of the outbox store gives `Errors.ValidationFailed` for a limit below 1. Before, MongoDB read each document of the tenant for the limit 0 (D385).
- The outbox has the new index `IX_MsgHatchOutbox_Purge` on `delivery.status` and `delivery.lastTryAtUtc.t` for the purge. The store creates it at the first use (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.
- Breaking: The field `flags` is an `Int64`, and a query finds a test message by its bit with `$bitsAllSet` and `$bitsAllClear` (D375). The store converts no text of a database of an earlier version, so delete its messages, or set `flags` to `NumberLong(1)` for the text `Test` and to `NumberLong(0)` for each other text. The store creates no index on `flags`, because a bit test cannot seek in it. A database of an earlier version keeps `IX_MsgHatchInbox_Flags` and `IX_MsgHatchOutbox_Flags` until a host drops them.

### 0.15.0 (2026-12-02)

- Fix: a JSON number with more digits than a BSON decimal gives `Errors.SerializationFailed` with no digits of the number in its message, so the log records of the store wrappers have no payload value.

### 0.8.0 (2026-11-26)

- Breaking: the constant `MongoDbStoreOptions.SectionName` is removed. `MongoDbStoreOptions.SectionKey` is `MongoDb`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:MongoDb`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `MongoDB.Driver` within the major 3 at the time of the pack, not on 3.14.0. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the MongoDB inbox, outbox, and registry settings stores with `UseMongoDbStores`, and the change stream dispatch signal with `UseMongoDbDispatchSignal`.

## MsgHatch.Data.Sqlite

### 0.24.0 (2026-12-05)

- The inbox store and the outbox store implement `ReleaseAsync`: they release a claimed message that the same claim still has (D457), with no change of the stored format or the schema. One `UPDATE` releases the messages of one lease end, and for the inbox of one tenant (D462).

### 0.22.0 (2026-12-05)

- The inbox store and the outbox store implement `CheckHealthAsync` with a read of the storage that changes no message (D441).

### 0.19.0 (2026-12-04)

- The type parameter `TTenantSource` of `UseSqliteTenantStores<TTenantSource>` has the attribute `DynamicallyAccessedMembers(PublicConstructors)`, so a trimmed host keeps the public constructors of the tenant source (D399). The package sets `IsAotCompatible`, so the trim and AOT analyzers check its code in each build. The API does not change. A host that runs the trim analyzer and gives its own type parameter to `UseSqliteTenantStores` gets IL2091, and adds the same attribute to its type parameter.

### 0.18.0 (2026-12-04)

- Each publish try in the column `Tries` has `providerResponse`, the text of the reply of the provider for a success, or null (D409). A cancel writes it as null. A try of an earlier version with no `providerResponse` reads as null, so the database keeps its format version.

### 0.17.0 (2026-12-04)

- `UseSqliteTenantStores()` has an overload with no type parameter, which takes the tenant source that another setup method selects, for example `UseTenantSource<TTenantSource>()` (D393). With no selected source, the startup validation fails. The overload with a type parameter stays.
- `UseSqliteStores` registers `SqliteTenantRegistryStore`, the tenant registry of D391, in the table `MsgHatchTenantEntry` of the database, and `UseSqliteTenantStores` registers it on the system file. With `UseStoredTenants` of `MsgHatch.Domain`, the tenants of the table are the tenant source, so `UseSqliteTenantStores` claims the files of the tenants of the registry. The schema creates the table with `CREATE TABLE IF NOT EXISTS` at the first connection, and the schema version stays 1, because an older instance reads no tenant table.

### 0.16.1 (2026-12-03)

- The inbox, outbox, and registry settings stores give `Errors.OperationCancelled` for a cancelled token, and open no connection (D-15). `Microsoft.Data.Sqlite` does not stop the wait for a busy database when the token cancels, so a stop can wait up to the command timeout. The section Options says so.
- A SQLite error gives an error type by its code (D-14): a read-only database or a refused permission gives `Rejected`, a corrupt file or a file that is not a database gives `SerializationFailed`, and each other error gives `Unavailable`. So a sender does not try again an error that a retry cannot fix.
- A null query or a null list of ids throws `ArgumentNullException` before the store opens a connection. Before, it gave `SerializationFailed` (D-14).
- The file and folder names of an id come from one string, with no string for each character (H-16). The names do not change.

### 0.16.0 (2026-12-02)

- The inbox store completes or fails a received message only when its stored lease end equals the lease end of the claimed message, and else gives `Errors.Conflict` (D373). So a late result after a lost lease no longer changes the message of a second claim.
- The stores read the highest version of `MsgHatchSchema` at the first use, and give `Errors.UnsupportedVersion` for a version that is newer than the code (D376).
- Breaking: `SqliteStoreOptionsValidator` and `SqliteTenantStoreOptionsValidator` are internal, because only the setup methods build them (D380). The setup validates the options at the start, as before.
- The outbox has the new partial index `IX_MsgHatchOutbox_Purge`, which gives the finished messages in the order of the purge. The schema creates it at the first connection, so an existing database gets it with no step of the host (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.
- Breaking: The column `Flags` is an `INTEGER`, and a query finds a test message by its bit (D375). The store converts no text of a database file of an earlier version, so delete the file, or set `Flags` to 1 for the text `Test` and to 0 for each other text. The store creates no index on `Flags`, because a bit test cannot seek in it. A file of an earlier version keeps `IX_MsgHatchInbox_Flags` and `IX_MsgHatchOutbox_Flags` until a host drops them.

### 0.12.0 (2026-12-01)

- Breaking: `UseSqliteTenantStores` puts each `.` of a tenant id into `{tenant}` as `%2E` (D359). So the tenant `acme.com` gives `msghatch-acme%2Ecom.db`, not `msghatch-acme.com.db`. Rename the file of such a tenant before the update.

### 0.10.1 (2026-11-30)

- A write that finds the database busy waits in SQLite, with sleeps of 1 to 100 ms, for the command timeout of the connection string (`Default Timeout`, 30 seconds by default). Before, `Microsoft.Data.Sqlite` tried again only after sleeps of 150 ms, so a writer could lose the lock to the other writers many times in a row, for example for 2.5 seconds at 20 events each second. The API, the options, and the timeout do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constants `SqliteStoreOptions.SectionName` and `SqliteTenantStoreOptions.SectionName` are removed. `SqliteStoreOptions.SectionKey` is `Sqlite`, and `SqliteTenantStoreOptions.SectionKey` is `SqliteTenants`, the keys of the sections under the root of `AddMsgHatch`, by default `MsgHatch:Sqlite` and `MsgHatch:SqliteTenants`. The sections follow the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.Data.Sqlite` within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the SQLite inbox, outbox, and registry settings stores on one database file with `UseSqliteStores`, and one database file for each tenant with `UseSqliteTenantStores<TTenantSource>`.

## MsgHatch.Dispatch.NamedPipes

### 0.24.1 (2026-12-05)

- The signal implements `IAsyncDisposable`: `DisposeAsync` stops the pipe servers at once, and each writer writes its waiting notification for at most 2 seconds (D467). Before, the dispose stopped the writers first, so the notification of the release at the stop could be lost. `Dispose` still stops both at once.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.

### 0.16.1 (2026-12-03)

- The write loop of a pipe owns its connection, and closes it when it ends (F-12). Before, a dispose closed the connection under a running write.

### 0.16.0 (2026-12-02)

- Breaking: `NamedPipeSignalOptionsValidator` is internal, because only `UseNamedPipeDispatchSignal` builds it (D380). The setup validates the options at the start, as before.
- Breaking: on Linux, the pipes are sockets in the folder of `XDG_RUNTIME_DIR`, and no longer in the temp folder (D385). A process of 0.16.0 and a process of an older version do not reach each other, so update all processes of a system together.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constant `NamedPipeSignalOptions.SectionName` is removed. `NamedPipeSignalOptions.SectionKey` is `NamedPipeSignal`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:NamedPipeSignal`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the named pipe dispatch signal between the processes of one machine with `UseNamedPipeDispatchSignal`.

## MsgHatch.Dispatch.RabbitMq

### 0.24.1 (2026-12-05)

- `DisposeAsync` publishes the waiting notifications for at most 2 seconds before the connection closes, and starts no new connection (D467). Before, the dispose stopped the publisher first, so the notification of the release at the stop could be lost.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.

### 0.16.1 (2026-12-03)

- The signal implements `IAsyncDisposable`: `DisposeAsync` stops the connection, and returns when it is closed (F-13). Before, the dispose only cancelled, and the connection closed after the container. `Dispose` still only cancels, for a container that disposes synchronously. A dispose while the broker does not answer the handshake of a connect returns after the abort time limit of the RabbitMQ client, 5 seconds.

### 0.16.0 (2026-12-02)

- Breaking: `RabbitMqSignalOptionsValidator` is internal, because only `UseRabbitMqDispatchSignal` builds it (D380). The setup validates the options at the start, as before.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constant `RabbitMqSignalOptions.SectionName` is removed. `RabbitMqSignalOptions.SectionKey` is `RabbitMqSignal`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:RabbitMqSignal`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the RabbitMQ dispatch signal between the hosts of one system with `UseRabbitMqDispatchSignal`.

## MsgHatch.Domain

### 0.24.2 (2026-12-05)

- A failed notify after a resume of a channel or a retry of messages gives the Warning event 1805, and a failed notify after a channel check that marks a channel up gives the Warning event 1409. The command or the check keeps its result (D469). Before, an error of the notify was dropped with no log, and an exception failed the command after the store held the change, or skipped the event 1403 of a provider check.

### 0.24.1 (2026-12-05)

- At a stop, the dispatch loops release the claimed messages that no worker started at once, while the running pipelines and sends end (D464). Before, the release waited for each running pipeline and send and for their records, so a slow send or store could use up the 5 seconds of D383 before the release. A message that a worker reads after the stop goes into a second release after the workers end. `ProcessPendingAsync` and `DispatchPendingAsync` release the positions of their batch that did not start at the cancel at once.
- The tenant dispatch stores of `UseStorageForEachTenant` release in the store of each tenant at the same time, so a store that answers slowly does not hold the others. An exception of one store becomes `Errors.Exception`, and the other stores still release their messages. A claim whose tenant claim is cancelled at the stop keeps the messages that it claimed before, so the loop releases them (D465).
- An exception of the notify after a release no longer leaves `RunAsync`. An exception or an error of this notify gives the new Warning event 1408 with the topic and the error.
- The new section "Stop of the host" gives the grace period of the container: a `ShutdownTimeout` of 20 seconds and a grace period of 30 seconds (D463).

### 0.24.0 (2026-12-05)

- Breaking: `IInboxDispatchStore` and `IOutboxDispatchStore` get `ValueTask<ErrorOr<int>> ReleaseAsync(IReadOnlyList<T> messages, DateTime nowUtc, CancellationToken ct)` with no default implementation (D457, D459), so a dispatch store of the host implements it. The store releases each given message whose stored lease end equals the lease end of the given message: it sets `NextTryAtUtc` to `nowUtc`, ends the lease, and adds no try. It gives the number of the released messages.
- At a stop, the dispatch loops release the claimed messages that no worker started, so these messages do not wait for the end of their lease. `ProcessPendingAsync` and `DispatchPendingAsync` release the messages of their batch that did not start before the cancel. A release of one message or more notifies the topic of the loop. The loop logs the Information event 1406 with both counts, or the Warning event 1407 for a store error or an exception (D458).
- The new method `DeliveryState.ReleasedAt(DateTime? claimedLeaseUntilUtc, DateTime nowUtc)` gives the released state, or null when the message has no lease end or the two lease ends differ (D457).

### 0.23.0 (2026-12-05)

- `TelemetryOptions` has `InboxTrace` of the new enum `InboxTraceMode`, in the section `Telemetry` under the root, and `ConfigureTelemetry` changes it in code (D453). The mode `Parent` makes the `process` span of the first try of an inbox message a child of its stored trace context, with a link to it and to the ambient span (D452). The default `Link` keeps the new trace with a link.
- An inbox message with no `process` span gives its stored trace context to its outgoing messages, in place of the id of the current activity of the loop (D455).
- The inbox loop and the outbox loop of each channel begin the logger scope `LinkedTraceId` for each message with a stored trace context, so each log record of the work of the message has the trace id of the stage before it (D454).

### 0.22.0 (2026-12-05)

- Breaking: `IInboxDispatchStore` and `IOutboxDispatchStore` get `ValueTask<Error?> CheckHealthAsync(CancellationToken ct)`, so a host with its own dispatch store implements it (D439, D441).
- The health checks of `Microsoft.Extensions.Diagnostics.HealthChecks`: `WithDispatchHealthCheck`, `WithInboxStoreHealthCheck`, `WithOutboxStoreHealthCheck`, `WithOutboxBacklogHealthCheck`, and `WithChannelHealthCheck`, with the options classes `DispatchCheckOptions`, `StoreCheckOptions`, `BacklogCheckOptions`, and `ChannelCheckOptions` (D430 to D436).
- A channel check checks the provider of an idle channel in the background when its last answer is older than `ProviderCheckAfter` (D437).
- The events 1505 and 1506 record a failed health check of the store of a tenant and its recovery, with the tenant id. The package depends on `Microsoft.Extensions.Diagnostics.HealthChecks` (D438).

### 0.18.0 (2026-12-04)

- `PublishReceipt` and `PublishTry` have the init property `ProviderResponse`: the text of the reply of the provider for a success, with no status code, or null (D409). Their constructors and their deconstruction do not change. The dispatch copies the response from the receipt to the try, and `MsgHatchJson.DeserializeTries` reads a try with no `providerResponse` as null.
- `Errors` has two new transient types (D440): `Unauthenticated` (401), when a provider refuses the credentials of a channel, and `CredentialsUnavailable` (424), when the credential source of a channel gives no credentials. `Errors.Find` knows both codes.

### 0.17.1 (2026-12-04)

- Breaking: `ITenantCacheBackend.TryGetAsync` and `SetAsync` are now `TryGetTenantListAsync` and `SetTenantListAsync`, so a later cache with one entry for each tenant can add members for one tenant.
- The log events hold the meaningless ids of their fact (D37). A send, a record of a try, and a dispatch exception of an outgoing message (1350, 1351, 1306, 1307, 1400) hold the received message `MessageId`, the `MessageType`, and the `UserId` or the `CompanyId` of a user target or a company target. A route that the pipeline skips or that fails (1012, 1013) holds the `UserId` or the `CompanyId` of its target. A failed notify of the dispatch signal (1010) holds the received message, its type, its tenant, and its flags. The add of the outbox (1300, 1301) holds the received message and the type of the first message.
- The management events of the inbox (1214, 1215), the outbox (1318, 1319), and the delivery (1800, 1801, 1803) hold the id of the call and each filter that names one thing: `OutgoingMessageId`, `MessageId`, `MessageType`, `Channel`, `UserId`, and `CompanyId`. A list of ids gives its id only when it has one id. A failed pause or resume (1801) holds the channel. A failed watch of the traffic (3402) holds the company.
- The event 1803 makes the text of its filters only when the logger writes the level Information. The pipeline resolves its logger one time for each scope, at its first record.

### 0.17.0 (2026-12-04)

- The tenant cache (D412): `UseStoredTenants` puts the tenant registry store behind a caching wrapper with the backend contract `ITenantCacheBackend`, a default backend in the process, `UseTenantCache` for another backend, `ITenantCache` for an invalidation after a change outside the library, and `TenantCacheOptions` in the section `TenantCache`.
- `ITenantRegistryStore` keeps the tenants of the whole system as `TenantEntry` values, with a save with the revision rule of D79 and a lookup of one tenant by its key (D391). `UseInMemoryStores` registers `InMemoryTenantRegistryStore`, and `UseTenantRegistryStore` registers a store of the host. The logging wrapper of the store logs the events 2919 to 2924, with the tenant id and the revision, and never the display name or the description. `TenantEntryRules` checks an entry with the lengths of the registry entries (D171).
- `ITenantQueries` and `ITenantCommands` manage the tenant registry (D394). `GetTenantsAsync(TenantQuery)` gives a `TenantPage` with `Limit`, by default 100 and at most 500, and the cursor `After`, the id of the last tenant of the page before. `GetTenantAsync`, `SaveTenantAsync` with the expected revision, and `DeleteTenantAsync` act on one tenant. `AddMsgHatch` registers the in-process implementation, which runs `TenantEntryRules` first, and gives `NotFound` with no tenant registry store. The tenants belong to the whole system, so a command of a tenant key gives `Rejected`. `UseTenantQueries` and `UseTenantCommands` select another implementation, for example an HTTP client. The logging wrappers log the events 2925 to 2930. A delete removes the entry only: the messages, the subscriptions, and the templates of the tenant stay (D395).
- `UseStoredTenants()` selects the tenant registry as the tenant source (D391). Its list has the ordinal order of the ids, and its `ContainsAsync` searches the cached list (D412). A host with `UseStoredTenants` and no tenant registry store fails at the start.
- `UseConfiguredTenants()` selects the tenants of the configuration as the tenant source (D392). `ConfiguredTenantOptions` binds the list `Ids` from the section `Tenants` under the root, by default `MsgHatch:Tenants`. The validation refuses an id that `TenantId.Create` refuses, and an id that is in the list two times. The source gives the ids in the order of the configuration, and reads a change of the configuration with no restart.
- `UseTenantSource<TTenantSource>()` and its factory overload select the tenant source of the host apart from the storage, with its logging wrapper (D393). A second selection of a tenant source gives a setup error with the names of both setup methods. `UseStorageForEachTenant` has an overload with no tenant source, which takes the selected source, and the startup validation fails when no setup method selects one. The overloads with a tenant source stay.

### 0.16.1 (2026-12-03)

- The in-memory outbox keeps the pending messages of each channel in an index in the claim order of D144, so a claim reads only the due messages of its channel (A-17). A claim next to 10,000 finished messages takes about 0.2 µs, and no longer about 93 µs.
- The outbox records the try of a finished send with its own token, which cancels 5 seconds after the stop token of `RunAsync` or `DispatchPendingAsync` (D383, A-6). Before, a stop of the host also cancelled this record, so the message went again after its lease. The inbox completes or fails a received message after a finished pipeline with the same kind of token.
- An `Errors.OperationCancelled` of a send counts as a stop of the host only when the stop token is cancelled (D383, A-5). Otherwise the send gives a transient try. Before, a transport that gave `OperationCancelled` for its own time limit sent its message again with no try and no end.
- A send ends at the end of the lease of its message minus `LeaseSafetyMargin`, and at most `Lease` after its start, and gives a transient try with `Errors.Unavailable` (A-2). So a send that does not end, for example to a slow SignalR client, holds a worker only until then. The sends of one claim share one timer.
- A transient error of a route, for example `Errors.Unavailable` of a template store, makes the event fail with that error before the store of its outgoing messages, so the inbox tries the event again (A-7). Before, the pipeline stored the outgoing messages of the other routes, and the event did not come again. Each failed route logs the Warning event 1013.
- `MsgHatchJson` gives `Errors.UnsupportedVersion` for a stored message with a content type, a trace type, or an enum value that this code does not know (A-8). So an older instance leaves the message to a newer one. Before, it gave `Errors.SerializationFailed`.
- A tenant store whose claim throws stops only the claim of that tenant: the claim logs the event 1502 for the tenant, and claims the other tenants (A-10). Before, the exception stopped the claim of each tenant.
- An exception of `IDispatchSignal.NotifyAsync` after the store of an event logs the Warning event 1010, and the event gives no error, because its outgoing messages are stored (D102, A-18). `IRegistryCommands.CheckChannelAsync` gives `Errors.Exception` for a health check that throws, and adds no row to the state history.
- The work methods of the inbox and the outbox take their state machines from a pool (A-11). With a transport that yields, a send of `DispatchPendingAsync` allocates 309 B, and 950 B before.
- The startup error of `DefaultLanguage` says that a host with `InvariantGlobalization` has no predefined culture, and the README says that MsgHatch needs the ICU culture data of .NET (B-14, G-15).
- The traffic monitor drops the history of a tenant with no traffic in its kept seconds and no watcher, so an idle tenant keeps no memory (B-2). Its next traffic adds it again, and `GetScopesAsync` gives it again.
- The service provider of a tenant service gives itself for `IServiceProvider` and `IKeyedServiceProvider`, so a tenant service that takes the provider gets the services of its own tenant key (B-4). Before, it got the root provider, with the services of `TenantKey.None`.
- The traffic counter adds no count when no take of the traffic monitor ran for 16 seconds, and logs the Warning event 3405 one time (B-5). So the counts do not grow in a host that does not run `ITrafficMonitor.RunAsync`. The next take starts the counts again.
- The first tick of the traffic monitor starts at the oldest second whose bucket holds counts, so a count from before the start of the monitor gets its own second (B-6). Before, such a count showed 16 seconds later in another second.
- The registry keeps a copy of the list `DisabledChannels` of a saved message type entry, so a later change of the list of the caller does not change the registry (B-11).

### 0.16.0 (2026-12-02)

- Breaking: `IInboxDispatchStore.CompleteAsync` and `FailAsync` change a received message only when its stored `LeaseUntilUtc` equals the one of the claimed message, and else give `Errors.Conflict` (D373). An inbox store of the host must make the same check. `InboxWork` reads a `Conflict` as a lost lease: it logs the Information event 1405, and counts no result. The logging wrapper of the store logs such a `Conflict` at the level Information. So a late result of a worker after its lease never sets a message of a second claim back to `Pending`.
- Breaking: `ChannelState.ChangeAsync` takes `CancellationToken ct`, and gives it to the read and the insert (D379).
- Breaking: `ChannelDownOptionsValidator`, `DispatchOptionsValidator`, `MsgHatchOptionsValidator`, `RegistryOptionsValidator`, `RetryOptionsValidator`, `TestDeliveryOptionsValidator`, `TrafficOptionsValidator`, `TenantInboxDispatchStore`, and `TenantOutboxDispatchStore` are internal, because only the setup methods build them (D380). The setup validates the options at the start, and selects the dispatch stores of each tenant, as before.
- Breaking: `INotificationService.AcceptAsync`, `ProcessAsync`, and `PreviewAsync` give `Errors.ValidationFailed` for a context with the message id `Guid.Empty` or the tenant `default(TenantId)`, and call no store and no router (D385).
- Breaking: A second `RunAsync` of one `IInboxProcessor` or `IOutboxDispatcher`, while the first one runs, throws `InvalidOperationException` (D385).
- Breaking: `UserId`, `CompanyId`, and `TenantId` refuse a text that is not valid UTF-16, for example an unpaired surrogate (D385).
- Breaking: Each command of `IRegistryCommands` of a tenant key gives `Errors.ValidationFailed` of `DeliveryRules.CheckGlobalAction`, because the registry belongs to the whole system (D385).
- Breaking: `DeliveryRules` refuses a time of the kind `DateTimeKind.Local`, and a filter `Type` or `Channel` that is the default of its id type. `DeliveryRules.CheckPurge` takes the finish time between the tenant key and the maximum count, and refuses a finish time of the kind `DateTimeKind.Local` (D385).
- Breaking: `RegistryEntryRules` refuses an entry whose channel, message type, or disabled channel is the default of its id type (D385).
- Breaking: A name of `ChannelId` or `MessageType`, and the name of a content type or a trace type, has at most 127 characters. `ChannelId.Create` and `MessageType.Create` check a name from outside, and give `Errors.ValidationFailed` for an invalid name, as `UserId.Create` does (B-8, D385).
- Breaking: a watch of `ITrafficQueries` adds no tenant and no company to `GetScopesAsync`, and keeps no history for a tenant with no traffic. Only the traffic adds them (D385).
- Breaking: `MessageFlags` has the underlying type `long`, so it has 64 bits for flags (D375). The stores keep the flags as a signed 64-bit integer, and find a test message by its bit, so a new flag needs no migration of a store. `MsgHatchJson` writes the names of the flags, and reads the names or a number.
- In a host with no outbox store, for example with `Roles.None`, each call of the in-process `IDeliveryQueries`, `IDeliveryCommands`, `IRegistryQueries`, and `IRegistryCommands` gives `Errors.NotFound`, which names `UseDeliveryApiClient` or `UseRegistryApiClient`. Before, the resolve threw `InvalidOperationException` (D385).
- The records with a list, for example `MessagePage<T>`, `ClaimResult<T>`, `RegistryEntries`, and `TrafficSecond`, compare the items of their lists and dictionaries in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, they compared the lists by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.15.0 (2026-12-02)

- An `Errors.Exception` from an exception of host code has the name of the exception type as its message, and keeps the exception in `Error.Exception` (D368). This applies to a router or a loader of the pipeline, a transport or an upgrade function that throws, and a claim that throws. So `LastError` of the inbox and `PublishTry.ErrorMessage` keep no text of the exception, for example no email address. The inbox logs the event 1401 with the exception, as the outbox logs the event 1400.
- `ITenantSource.ContainsAsync` tells whether the source has one tenant (D370). The management routes of the `.AspNetCore` packages call it for each request with the query value `tenantId`, and refuse a tenant that it does not find. Its default reads the whole list of `GetTenantsAsync`, so each source still compiles, and a source that reads a store overrides it with a lookup of one tenant. The logging wrapper forwards it, and logs the tenant id with the events 1503 and 1504.

### 0.13.0 (2026-12-02)

- Breaking: `DeliveryTargetKind` has the new member `Addresses` at the end (D352). It is the target of the fixed address lists of the channel settings, and its id names the lists. A switch on the kind needs one more case. `DeterministicId` writes the byte `l` for it, so an address target and a company target with the same id give different ids.
- `IAddressListSettings` with the nullable lists `To`, `Cc`, and `Bcc` (D351). A router reads the address lists of the channel settings through it, with no reference to the channel package.
- The default `ITrafficScopeResolver` of `UseTrafficMonitoring` gives no company for an address target, because a router of the host can give it another id.
- `PayloadBuilder.AsChannel` with a composer factory, as `MessageBuilder.AsChannel` has. A channel package gives its composer the named options of the content type with it, for example the sender options of an email registration.

### 0.12.0 (2026-12-01)

- A claim round of a dispatch loop that throws, for example in the health check of a transport of the host, no longer stops the loop. The loop logs the event 1404 at the level Error, waits the poll delay, and claims again. The work queue completes at each end of the claim loop, so its workers end with it.

### 0.11.0 (2026-12-01)

- The traffic monitoring (D343 to D345): `UseTrafficMonitoring` with `TrafficOptions.HistorySeconds`, the traffic wrappers of the dispatch stores, `ITrafficMonitor`, `ITrafficQueries` with `UseTrafficQueries`, `ITrafficScopeResolver`, and `TrafficRules`. `AddMsgHatch` registers the in-process `ITrafficQueries`, which gives `ValidationFailed` with no traffic monitoring.

### 0.9.0 (2026-11-26)

- Breaking: `MsgHatchBuilder.UseInboxStore` with a factory has the optional parameter `lifetime`, by default `ServiceLifetime.Singleton`. A caller compiled against 0.8.0 must compile again, and its source does not change. A storage package selects a scoped inbox tenant store with it, for example the inbox in the transaction of the host of `MsgHatch.Data.EFCore` (D332). The other stores stay singletons.

### 0.8.0 (2026-11-26)

- Breaking: the constant `SectionName` is removed from each options class. `MsgHatchOptions.DefaultSectionKey` is the default root, `MsgHatch`, and each other options class has the constant `SectionKey`, the key of its section under the root, for example `RetryOptions.SectionKey`. The default paths do not change.
- `AddMsgHatch` has the parameter `configSectionPath`, the root of all configuration sections of MsgHatch, for example `App:Messaging`. The sections of the core and of the other MsgHatch packages follow the root. `MsgHatchBuilder` has `ConfigSectionPath` and `SectionPathOf`. The first call of `AddMsgHatch` sets the root, and a later call with another root fails the startup validation.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable versions of the `Microsoft.Extensions` packages within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.2.0 (2026-11-23)

- The delivery target kind `Tenant`: a target for all users of the tenant of the message, with an empty target id. A router of the host can return it, for example for a SignalR message to a whole tenant. The deterministic id of a tenant target differs from the id of a user target and of a company target.

### 0.1.2 (2026-11-23)

- Fix: a second call of `AddMsgHatch` bound the section `MsgHatch` again, so a value of the configuration replaced a value from code of an earlier call. Now only the first call binds the options, and a value from code wins in each order of the calls.

### 0.1.0 (2026-11-22)

- The first version: the DI builder, the message registration, the inbox processor and the outbox dispatcher, the stores and the in-memory stores, the registries, the dispatch signal in one process, a storage for each tenant, the delivery and registry APIs, and the telemetry.

## MsgHatch.Inbound.MassTransit

### 0.21.0 (2026-12-05)

- The first version: the inbound MassTransit adapter with `UseMassTransitInbound` and `MsgHatchConsumer<TEvent>` (D415 to D424).

## MsgHatch.SourceGeneration.Http

### 0.16.1 (2026-12-03)

- The generated client gives `Errors.Unavailable` when the connection ends during the read of a response body, also of an error response (G-4). Before, the `IOException` came out of the client, against D236.
- The model of the pipeline holds the diagnostics as plain values, so an edit that does not change the interface takes the output from the cache, also in an error state (G-14). An `[HttpApi]` or an `[HttpCall]` with no arguments gives `MSGHATCH003` or `MSGHATCH004`. Before, the generator failed with an exception.
- The generated client uses `ConfigureAwait(false)` on each await, so a caller with a synchronization context, for example a desktop app, gets no continuation on that context (X-3).

### 0.16.0 (2026-12-02)

- The first version of this assembly: the HTTP API client generator with the rules `MSGHATCH002` to `MSGHATCH010`, from `MsgHatch.SourceGeneration` (D385).
- The titles and the messages of the diagnostics, and the texts of the errors of the generated clients, state the rule that the code or the response breaks, and the fix (D397). The ids of the diagnostics and the error codes do not change.

## MsgHatch.SourceGeneration

### 0.16.1 (2026-12-03)

- A placeholder payload type in a containing type that is not `partial` gives `MSGHATCH001` for the containing type, and gets no writer (G-13). Before, the generator wrote the writer, and the compile failed with CS0260. The message of `MSGHATCH001` now names the type that must be `partial` and the payload type.
- The generated writer reads an `[Obsolete]` property with no warning CS0612 or CS0618 (G-13).
- The model of the pipeline holds the diagnostic as plain values and no `Location`, so an edit that does not change the payload type takes the output from the cache, also in an error state (G-14).

### 0.16.0 (2026-12-02)

- Breaking: the HTTP API client generator and the rules `MSGHATCH002` to `MSGHATCH010` move to the assembly `MsgHatch.SourceGeneration.Http` (D385). `MsgHatch.Templates` carries only the placeholder payload generator.
- The titles and the messages of the diagnostics state the rule that the code breaks, and the fix (D397). The ids of the diagnostics do not change.

### 0.1.0 (2026-11-22)

- The first version: the placeholder payload generator with the rule `MSGHATCH001`, and the HTTP API client generator with the rules `MSGHATCH002` to `MSGHATCH010`.

## MsgHatch.Subscriptions.AdminUI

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

## MsgHatch.Subscriptions.Api.Client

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

## MsgHatch.Subscriptions.Api.Contracts

### 0.16.0 (2026-12-02)

- Breaking: the list body is `SubscriptionPageResponse` in place of a list of `SubscriptionResponse`, and the new `SubscriptionCountResponse` is the body of the counts (D377). `SubscriptionEndpointJson` has the two new types, and no member for a list of `SubscriptionResponse`.
- Breaking: The JSON contexts read an enum value only as its name, so an integer, also an integer in a string, is invalid JSON and gives 400. A null value of a property that is not nullable is invalid JSON too (D385).
- The request and response records with a list, for example `RoutingVerificationBody` and `SubscriptionPageResponse`, compare the items of their lists and dictionaries in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, they compared the lists by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- `SubscriptionRecipientsBody` reads the recipient kind `Addresses` with no users (D351). The address lists stay in the settings JSON.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the bodies of the subscription management API with their JSON context, and `JsonChannelSettings`.

## MsgHatch.Subscriptions.AspNetCore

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

## MsgHatch.Subscriptions.Caching.FusionCache

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.

### 0.16.1 (2026-12-03)

- Each entry gets the default entry options of the named FusionCache `MsgHatch.Subscriptions`, with the expiration of the cache options as its duration, for example a `Size` for a memory cache with a size limit (C-11). Before, each set on such a memory cache failed with `Unavailable`.

### 0.16.0 (2026-12-02)

- Breaking: the constructor of `FusionCacheSubscriptionBackend` also takes `ChannelSettingsJson`. `UseFusionSubscriptionCache` gives it.
- A distributed level of the named FusionCache keeps the subscriptions as the UTF-8 JSON bytes of the format of the cached subscriptions (D387). Another instance reads them with no call of the store. Before, the lists stayed out of the distributed level (D360). The key of each entry ends with `:v1`, the version of the format.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.12.0 (2026-12-01)

- The lists of subscriptions stay out of a distributed level of the named FusionCache (D360), because a general serializer reads the owner of a subscription back as the default level. A backplane still sends the invalidations to the other instances.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `ZiggyCreatures.FusionCache` within the major 2 at the time of the pack, not on 2.9.0. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the FusionCache backend of the subscription cache with `UseFusionSubscriptionCache`.

## MsgHatch.Subscriptions.Caching.Hybrid

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.
- A trimmed publish gives the warning IL2104 for `Microsoft.Extensions.Caching.Hybrid`, because the default JSON serializer of HybridCache uses reflection (D402). The setup method adds its own serializer for the entries of the package, so the entries do not use the default serializer.

### 0.16.0 (2026-12-02)

- A distributed level of HybridCache keeps the subscriptions in the format of the cached subscriptions, with the serializer of the setup (D387). Another instance reads them with no call of the store. Before, the entry wrote an empty object for the distributed level, and each instance read the store (D360). The key of each entry ends with `:v1`, the version of the format, so the entries of an older version are misses.
- `HybridCacheSubscriptionEntry` compares the items of its list in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, it compared the list by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.12.0 (2026-12-01)

- `HybridCacheSubscriptionEntry` replaces the default JSON of HybridCache with an empty object (D360). The default JSON read a subscription back with the default level as its owner and with no ids, so another instance on a distributed cache routed with a changed subscription. Now that instance reads a miss and asks the store. A serializer of the entry that the host registers still works.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.Extensions.Caching.Hybrid` within the major 10 at the time of the pack, not on 10.11.0. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the HybridCache backend of the subscription cache with `UseHybridSubscriptionCache`.

## MsgHatch.Subscriptions.Data.EFCore.MySql

### 0.19.0 (2026-12-04)

- `UseEntityFrameworkMySqlSubscriptionStore` has `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because EF Core is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.
- The package depends on `MsgHatch.Data.EFCore.MySql` with the exact version 0.19.0 (D372), which marks its setup methods with `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400). Update the two packages together.

### 0.16.1 (2026-12-03)

- The package depends on `MsgHatch.Data.EFCore.MySql` with the exact version 0.16.1 (D372), which has fixes of phase 65. Update the two packages together.

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.EFCore.MySql` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The README uses the synchronous `ScriptMsgHatchMigrations` of `MsgHatch.Data.EFCore` 0.16.0 (D379).
- `UseEntityFrameworkMySqlSubscriptionStore` takes the optional hook `Action<MySqlDbContextOptionsBuilder>` for the MySQL options, for example a retry on a transient failure (D385).
- The new migration `QueryIndexes` adds `Level` to the index `IX_Subscription_Type`, and adds the indexes `IX_Subscription_Company` and `IX_Subscription_User`. `MigrateMsgHatchAsync` applies it (D385).

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.7.0 (2026-11-25)

- The first version: `UseEntityFrameworkMySqlSubscriptionStore`, the collation of the dialect of `MsgHatch.Data.EFCore.MySql`, and the migrations of `MsgHatchSubscriptionDbContext` for MySQL.

## MsgHatch.Subscriptions.Data.EFCore.PostgreSql

### 0.24.1 (2026-12-05)

- The package depends on `MsgHatch.Data.EFCore.PostgreSql` with the exact version 0.24.1 (D372), which writes the waiting notifications of its signal at the dispose (D467). Update the two packages together.

### 0.23.0 (2026-12-05)

- The package depends on `MsgHatch.Data.EFCore.PostgreSql` with the exact version 0.23.0 (D372), which gives the listening connection of the PostgreSQL signal a `Timeout` of 5 seconds (D461). Update the two packages together.

### 0.19.0 (2026-12-04)

- `UseEntityFrameworkPostgreSqlSubscriptionStore` has `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because EF Core is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.
- The package depends on `MsgHatch.Data.EFCore.PostgreSql` with the exact version 0.19.0 (D372), which marks its setup methods with `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400). Update the two packages together.

### 0.16.1 (2026-12-03)

- The package depends on `MsgHatch.Data.EFCore.PostgreSql` with the exact version 0.16.1 (D372), which has fixes of phase 65. Update the two packages together.

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.EFCore.PostgreSql` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The README uses the synchronous `ScriptMsgHatchMigrations` of `MsgHatch.Data.EFCore` 0.16.0 (D379).
- The new migration `QueryIndexes` adds `Level` to the index `IX_Subscription_Type`, and adds the indexes `IX_Subscription_Company` and `IX_Subscription_User`. `MigrateMsgHatchAsync` applies it (D385).

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.7.0 (2026-11-25)

- Breaking: the new column `OwnerKey` holds the SHA-256 of the 7 key values of a subscription, and the unique index `UX_Subscription_Owner` has only this column. The new index `IX_Subscription_Type` on the tenant and the message type serves the delivery read. The new `Initial` migration of the package creates them, so a database of an earlier version needs a new database or a manual change.

### 0.5.0 (2026-11-24)

- Breaking: the columns `Settings` and `NamedUsers` are `json`, not `text`, and have no collation. The option `JsonColumnType` selects another type, for example `jsonb`.
- Breaking: the table, the index, and the history table drop the prefix `MsgHatch`: `Subscription`, `UX_Subscription_Owner`, and `__SubscriptionMigrations`. The SQLite and MongoDB stores keep the prefix. The `Initial` migration of the package creates the new names.

### 0.4.0 (2026-11-24)

- The first version: `UseEntityFrameworkPostgreSqlSubscriptionStore`, the collation of the dialect of `MsgHatch.Data.EFCore.PostgreSql`, and the migrations of `MsgHatchSubscriptionDbContext` for PostgreSQL.

## MsgHatch.Subscriptions.Data.EFCore.SqlServer

### 0.19.0 (2026-12-04)

- `UseEntityFrameworkSqlServerSubscriptionStore` has `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because EF Core is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.
- The package depends on `MsgHatch.Data.EFCore.SqlServer` with the exact version 0.19.0 (D372), which marks its setup methods with `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400). Update the two packages together.

### 0.16.1 (2026-12-03)

- The package depends on `MsgHatch.Data.EFCore.SqlServer` with the exact version 0.16.1 (D372), which has fixes of phase 65. Update the two packages together.

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.EFCore.SqlServer` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The README uses the synchronous `ScriptMsgHatchMigrations` of `MsgHatch.Data.EFCore` 0.16.0 (D379).
- The new migration `QueryIndexes` adds `Level` to the index `IX_Subscription_Type`, and adds the indexes `IX_Subscription_Company` and `IX_Subscription_User`. `MigrateMsgHatchAsync` applies it (D385).

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.7.0 (2026-11-25)

- Breaking: the new column `OwnerKey` holds the SHA-256 of the 7 key values of a subscription, and the unique index `UX_Subscription_Owner` has only this column. The new index `IX_Subscription_Type` on the tenant and the message type serves the delivery read. The new `Initial` migration of the package creates them, so a database of an earlier version needs a new database or a manual change.

### 0.5.0 (2026-11-24)

- The option `JsonColumnType = "json"` gives the columns `Settings` and `NamedUsers` the type `json` of SQL Server 2025 and Azure SQL. With no option, they stay `nvarchar(max)`. Breaking: a JSON column has no collation.
- Breaking: the table, the index, and the history table drop the prefix `MsgHatch`: `Subscription`, `UX_Subscription_Owner`, and `__SubscriptionMigrations`. The SQLite and MongoDB stores keep the prefix. The `Initial` migration of the package creates the new names.

### 0.3.0 (2026-11-24)

- The first version: `UseEntityFrameworkSqlServerSubscriptionStore`, the collation of the dialect of `MsgHatch.Data.EFCore.SqlServer`, and the migrations of `MsgHatchSubscriptionDbContext` for SQL Server.

## MsgHatch.Subscriptions.Data.EFCore

### 0.24.2 (2026-12-05)

- The package depends on `MsgHatch.Data.EFCore` with the exact version 0.24.2 (D372), which catches an exception of the inbox wake after the commit of the host (D469). Update the two packages together.

### 0.24.0 (2026-12-05)

- The package depends on `MsgHatch.Data.EFCore` with the exact version 0.24.0 (D372), which releases the claimed messages that did not start at a stop of the host (D457). Update the two packages together.

### 0.22.0 (2026-12-05)

- The package depends on `MsgHatch.Data.EFCore` with the exact version 0.22.0 (D372), which adds `CheckHealthAsync` to its inbox store and its outbox store (D441). Update the two packages together.

### 0.19.0 (2026-12-04)

- `UseEntityFrameworkSubscriptionStore` has `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because EF Core is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.
- The package depends on `MsgHatch.Data.EFCore` with the exact version 0.19.0 (D372), which marks its setup methods with `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400). Update the two packages together.

### 0.18.0 (2026-12-04)

- The package depends on `MsgHatch.Data.EFCore` with the exact version 0.18.0 (D372), which keeps the response of the provider with each publish try (D409). Update the two packages together.

### 0.16.1 (2026-12-03)

- With `MsgHatch.Data.EFCore` 0.16.1, a cancel that the provider reports as a database exception gives `Errors.OperationCancelled`, and a timeout of the connection pool gives `Errors.Unavailable` (E-4, E-5).
- Of two parallel writes of one owner, an error that the execution strategy of the provider puts into an `InvalidOperationException`, as Npgsql does for a serialization failure, gives `Errors.Conflict` for the second write, or writes it again, as a deadlock does (D385). Before, the exception left the store.

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.EFCore` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The store gives the subscriptions in pages in the ordinal order of the id text, and counts them for each message type and level (D377).
- `FindForDeliveryAsync` reads the companies and the users in batches of 1,000 ids of each list, so a delivery to more users than the parameter limit of the provider, for example 2,100 on SQL Server, no longer fails (D385).
- The index `IX_Subscription_Type` adds `Level`, and the new indexes `IX_Subscription_Company` and `IX_Subscription_User` serve the companies and the users of `FindForDeliveryAsync` (D385). A host with migrations of its own adds a migration.
- `AddAsync` and `UpdateAsync` check the rules 2.4.1 to 2.4.3 of the subscription domain in one serializable transaction with the write, and give `Errors.Conflict` (D385). Of two parallel writes of one owner that the database ends with a deadlock or a serialization failure, the store gives `Errors.Conflict` for the second, or writes it again.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- The store reads and writes the recipient kind `Addresses` of `MsgHatch.Subscriptions` 0.13.0 (D351). The kind stays text, and the address lists stay in the settings JSON, so the stored format does not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.7.0 (2026-11-25)

- Breaking: the new column `OwnerKey` holds the SHA-256 of the 7 key values of a subscription: the tenant, the message type, the level, the company, the user, the channel, and the recipient kind. The unique index `UX_Subscription_Owner` has only this column, so it has 32 bytes on each provider, also on MySQL, which refuses an index key of more than 3,072 bytes. The key compares bytes, so a `TextCollation` that ignores case gives one owner for each spelling of an id. The new index `IX_Subscription_Type` on the tenant and the message type serves the delivery read. A host with migrations of its own makes them again.
- The new package `MsgHatch.Subscriptions.Data.EFCore.MySql` ships the migrations for MySQL.
- With the dialect of a database with no schemas, the table is `MsgHatchSubscription` and the history table is `__MsgHatchSubscriptionMigrations`, with no schema.

### 0.5.0 (2026-11-24)

- Breaking: the columns `Settings` and `NamedUsers` get the JSON type of the option `JsonColumnType` or of the dialect, or else the text type of the provider, and no collation.
- The store asks the classifiers `IExceptionClassifier<MsgHatchSubscriptionDbContext>` of the host, then the dialect, and then the built-in mapping. Its constructor gets the optional parameter `classifiers`, and the setup method gives it the registered classifiers.
- Breaking: the table, the index, and the history table drop the prefix `MsgHatch`: `Subscription`, `UX_Subscription_Owner`, and `__SubscriptionMigrations`. The SQLite and MongoDB stores keep the prefix. A host with migrations of its own makes them again.

### 0.4.0 (2026-11-24)

- The new package `MsgHatch.Subscriptions.Data.EFCore.PostgreSql` ships the migrations for PostgreSQL. This package does not change.

### 0.3.0 (2026-11-24)

- Breaking: the package no longer gives the text columns the collation `Latin1_General_100_BIN2` on SQL Server. The collation comes from the option `TextCollation` of `EntityFrameworkStoreOptions`, or else from the dialect of a provider package, or else from the database.
- The store runs on each relational EF Core provider, for example SQLite. The startup validation fails only for a provider that is not relational.
- The migration step of `MsgHatch.Data.EFCore` applies the migrations of `MsgHatchSubscriptionDbContext` with the history table `__MsgHatchSubscriptionMigrations`. The new package `MsgHatch.Subscriptions.Data.EFCore.SqlServer` ships the migrations for SQL Server.

### 0.1.0 (2026-11-22)

- The first version: the EF Core subscription store with `UseEntityFrameworkSubscriptionStore`, with SQL Server as the provider.

## MsgHatch.Subscriptions.Data.FileSystem

### 0.24.0 (2026-12-05)

- The package depends on `MsgHatch.Data.FileSystem` with the exact version 0.24.0 (D372), which releases the claimed messages that did not start at a stop of the host (D457). Update the two packages together.

### 0.22.0 (2026-12-05)

- The package depends on `MsgHatch.Data.FileSystem` with the exact version 0.22.0 (D372), which adds `CheckHealthAsync` to its inbox store and its outbox store (D441). Update the two packages together.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.
- The package depends on `MsgHatch.Data.FileSystem` with the exact version 0.19.0 (D372), which sets `IsAotCompatible` (D399). Update the two packages together.

### 0.18.0 (2026-12-04)

- The package depends on `MsgHatch.Data.FileSystem` with the exact version 0.18.0 (D372), which keeps the response of the provider with each publish try (D409). Update the two packages together.

### 0.16.1 (2026-12-03)

- The package depends on `MsgHatch.Data.FileSystem` with the exact version 0.16.1 (D372), which has fixes of phase 65. Update the two packages together.

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.FileSystem` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The store gives the subscriptions in pages in the ordinal order of the id text, and counts them for each message type and level (D377).
- Breaking: the folder of a message type has the escaped name of the message type, for example `^order^shipped` for `OrderShipped`, and `FindForDeliveryAsync` keeps only the subscriptions of the message type (D385).
- A company or user id whose folder name has more than 255 characters gives `ValidationFailed` and not `Unavailable` (D385).
- The store checks the rules 2.4.2 and 2.4.3 of the subscription domain under the lock of the owner folder, and gives `Errors.Conflict` (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.
- The error of a subscription file that the store cannot read names the path of the file. A file with invalid JSON also gets the fix: correct the file, or move it out of the folder of the store.

### 0.13.0 (2026-12-02)

- The store reads and writes the recipient kind `Addresses` of `MsgHatch.Subscriptions` 0.13.0 (D351). The kind stays text, and the address lists stay in the settings JSON, so the stored format does not change.

### 0.12.0 (2026-12-01)

- Breaking: an id in a folder name has each `.` as `%2E` (D359). So the tenant `..` cannot read the subscriptions of the other tenants, and the users `bob.` and `bob` never share a folder on Windows. Move the folder of an id with a dot before the update.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the JSON file subscription store with `UseFileSubscriptionStore`.

## MsgHatch.Subscriptions.Data.MongoDb

### 0.24.1 (2026-12-05)

- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.24.1 (D372), which writes the waiting notifications of its signal at the dispose (D467). Update the two packages together.

### 0.24.0 (2026-12-05)

- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.24.0 (D372), which releases the claimed messages that did not start at a stop of the host (D457). Update the two packages together.

### 0.22.0 (2026-12-05)

- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.22.0 (D372), which adds `CheckHealthAsync` to its inbox store and its outbox store (D441). Update the two packages together.

### 0.19.0 (2026-12-04)

- `UseMongoDbSubscriptionStore` has `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because the MongoDB driver is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.
- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.19.0 (D372), which marks its setup methods with `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400). Update the two packages together.

### 0.18.0 (2026-12-04)

- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.18.0 (D372), which keeps the response of the provider with each publish try (D409). Update the two packages together.

### 0.16.1 (2026-12-03)

- The collections `MsgHatchSubscription` and `MsgHatchSubscriptionGuard` read the primary and write with the write concern `majority`, whatever the client of the host sets (F-1).
- `ConnectionString` of the shared `MongoDbStoreOptions` is required only when the setup makes the `IMongoClient` (F-4).
- A refused permission or login gives `Errors.Rejected`, and a document that the validator of a collection refuses gives `Errors.ValidationFailed` (F-10). Before, they gave `Errors.Unavailable`.

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.MongoDb` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The store gives the subscriptions in pages in the ordinal order of the id text, and counts them for each message type and level (D377).
- Breaking: the store needs a replica set or a sharded cluster. A create or an update checks the rules 2.4.2 and 2.4.3 in a transaction with a guard document of the new collection `MsgHatchSubscriptionGuard`, so two parallel writes of one owner cannot break the rules. On a standalone server, a create or an update gives `Errors.Unavailable` (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- The store reads and writes the recipient kind `Addresses` of `MsgHatch.Subscriptions` 0.13.0 (D351). The kind stays text, and the address lists stay in the settings JSON, so the stored format does not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the MongoDB subscription store with `UseMongoDbSubscriptionStore`.

## MsgHatch.Subscriptions.Data.Sqlite

### 0.24.0 (2026-12-05)

- The package depends on `MsgHatch.Data.Sqlite` with the exact version 0.24.0 (D372), which releases the claimed messages that did not start at a stop of the host (D457). Update the two packages together.

### 0.22.0 (2026-12-05)

- The package depends on `MsgHatch.Data.Sqlite` with the exact version 0.22.0 (D372), which adds `CheckHealthAsync` to its inbox store and its outbox store (D441). Update the two packages together.

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.
- The package depends on `MsgHatch.Data.Sqlite` with the exact version 0.19.0 (D372), which sets `IsAotCompatible` and annotates the type parameter of `UseSqliteTenantStores<TTenantSource>` (D399). Update the two packages together.

### 0.18.0 (2026-12-04)

- The package depends on `MsgHatch.Data.Sqlite` with the exact version 0.18.0 (D372), which keeps the response of the provider with each publish try (D409). Update the two packages together.

### 0.16.1 (2026-12-03)

- The store gives `Errors.OperationCancelled` for a cancelled token, and opens no connection (D-15). `Microsoft.Data.Sqlite` does not stop the wait for a busy database when the token cancels, so a stop can wait up to the command timeout. The section Options says so.

### 0.16.0 (2026-12-02)

- The package depends on `MsgHatch.Data.Sqlite` with the exact version 0.16.0 (D372), because it calls internal members of that package. Update the two packages together.
- The store reads the highest version of `MsgHatchSubscriptionSchema` at the first use, and gives `Errors.UnsupportedVersion` for a version that is newer than the code (D376).
- The store gives the subscriptions in pages in the ordinal order of the id text, and counts them for each message type and level (D377).
- The insert and the update check the rules 2.4.2 and 2.4.3 of the subscription domain in the same statement, and a change that breaks them gives `Errors.Conflict` (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- The store reads and writes the recipient kind `Addresses` of `MsgHatch.Subscriptions` 0.13.0 (D351). The kind stays text, and the address lists stay in the settings JSON, so the stored format does not change.

### 0.12.0 (2026-12-01)

- Breaking: `UseSqliteTenantSubscriptionStore` puts each `.` of a tenant id into `{tenant}` as `%2E` (D359), as `MsgHatch.Data.Sqlite` 0.12.0 does. Rename the file of such a tenant before the update.

### 0.10.1 (2026-11-30)

- The store waits for a busy database as `MsgHatch.Data.Sqlite` 0.10.1 does: in SQLite, with sleeps of 1 to 100 ms, for the command timeout of the connection string. The API, the options, and the timeout do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the SQLite subscription store with `UseSqliteSubscriptionStore`, and one file for each tenant with `UseSqliteTenantSubscriptionStore`.

## MsgHatch.Subscriptions

### 0.17.1 (2026-12-04)

- The log events hold the meaningless ids of their fact (D37). The events of a subscription (1104, 1106 to 1109, 1126, 1128 to 1131) hold its `MessageType`, its `Channel`, and the `CompanyId` and the `UserId` of its owner. A query and a count of the store and of the manager (1102, 1103, 1122 to 1125, 1140 to 1143) hold the message type, the company, and the user of their filters. The events of a company of the recipient directory (1114 to 1117) hold the `CompanyId`. An opt-out that the router applies (1118) holds the user or the company of its target. A failed call of the cache backend (1135) holds the type and the owner, and never the cache key. A failed company lookup of the traffic (1138) holds the `UserId`. The routing verifier (1136, 1137) holds the message type of the request, and never the list of the test users.
- The router reads its opt-outs with an index for the event 1118, so the loop allocates no enumerator.

### 0.16.1 (2026-12-03)

- A resolution indexes the subscriptions of its run by owner one time, so each user and channel reads only the subscriptions of its owners (C-6). A scope with 10,000 users that each own a subscription resolves in about 15 ms, and no longer in about 2 s.
- The caching wrapper of `UseSubscriptionCache` counts a generation for each owner at each change through the store. A read that started before a change removes the old list that it set, so the cache no longer keeps the old list until its expiration (C-4).
- The traffic scope resolver of `UseSubscriptions` keeps the company of a user that the directory finds for 10 minutes, for at most 10,000 users, so a change of the company shows after that time, and the memory no longer grows with each user. The resolver reads a user that the directory does not find again at the next closed second (C-13).

### 0.16.0 (2026-12-02)

- Breaking: `ISubscriptionQueries.GetSubscriptionsAsync` and `ISubscriptionStore.QueryAsync` give a `SubscriptionPage` of at most `SubscriptionQuery.Limit` items, 100 by default and at most 500, in the ordinal order of the id text, with the cursor `Next` for the query value `After` (D377). A store of the host implements the page and the new `ISubscriptionStore.CountAsync`.
- The new `ISubscriptionQueries.CountSubscriptionsAsync` gives a `SubscriptionCount` for each message type and level of the subscriptions that match the filters, with no page (D377). The routing verifier reads each page of the store, and accepts at most 100 test users and 20 languages (`RoutingVerificationRules`).
- Breaking: `SubscriptionCacheOptionsValidator` is internal, because only `UseSubscriptionCache` builds it (D380). The setup validates the options at the start, as before.
- Breaking: `SubscriptionDraftRules` refuses a draft whose message type, channel, or named user is the default of its id type, and a language that is empty or white space (D385).
- Breaking: `SubscriptionQueryRules` refuses a filter that is the default of its id type. `RoutingVerificationRules` refuses a test user or a message type that is the default of its id type (D385).
- Breaking: The constructor and a `with` of `SubscriptionRecipients` throw `ArgumentNullException` for a null list, and keep a copy of the list (D385).
- Breaking: `ISubscriptionStore.AddAsync` and `UpdateAsync` give `Errors.Conflict` also for the rules 2.4.2 and 2.4.3 of the subscription domain: an opt-out for all channels and a subscription for the scope users of one owner and message type. A store checks the rules in the lock or the transaction of the write, so two parallel changes cannot break them, and a store of a host must do the same (D385). The in-memory store does.
- The resolution reads the subscriptions of each level in the order of their id, so the order of the rows of a store never decides which of two subscriptions of one rank applies (D385).
- `UseSubscriptionCache` also registers `ChannelSettingsJson`, which a cache backend uses for the channel settings of the cached subscriptions (D387).
- The records with a list or a dictionary, for example `CompanyProfile`, `UserProfile`, and `SubscriptionResolution`, compare the items of their lists and dictionaries in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, they compared the lists by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.13.0 (2026-12-02)

- Breaking: `RecipientKind` has the new member `Addresses` at the end, with `SubscriptionRecipients.Addresses` (D351). A switch on the kind needs one more case.
- Breaking: `TargetSource` has the new member `Addresses`, and `AddressSource` the new member `ChannelSettings`, at the end, for the resolution trace of a subscription for addresses.
- A subscription for addresses of the default or the company level sends one message to the address lists of its settings, with the target `Addresses` and no address (D352). The language comes from the settings, or else from the default language of the owner company, or else from `MsgHatchOptions.DefaultLanguage`. The router loads the profile of the owner company for it.
- The rules 2.3.14 and 2.3.15 of a change: a subscription for addresses has settings with at least one `To` address, and a subscription with other recipients has no address in `To`, `Cc`, or `Bcc`. `SubscriptionDraftRules` checks them, so a client gives the same error with no HTTP call.
- The traffic scope resolver of `UseSubscriptions` gives the id of an address target as the company, or no company for an empty id.

### 0.11.0 (2026-12-01)

- With `UseTrafficMonitoring` of `MsgHatch.Domain` 0.11.0, `UseSubscriptions` selects an `ITrafficScopeResolver` that reads the company of a user from the recipient directory, one time for each user, so the seconds of a company have the tries of its users (D345). A directory error gives no company and one Warning with the event id 1138.

### 0.8.0 (2026-11-26)

- Breaking: the constant `SubscriptionCacheOptions.SectionName` is removed. `SubscriptionCacheOptions.SectionKey` is `SubscriptionCache`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:SubscriptionCache`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the subscription router with `UseSubscriptions`, the management API, the routing verifier, the recipient directory contract, the in-memory subscription store, and the subscription cache wrapper.

## MsgHatch.Templates.AdminUI

### 0.16.1 (2026-12-03)

- Each page cancels its calls when it closes, and makes no navigation after a call that its close cancelled (D384).
- A page loads its data only when `RendererInfo.IsInteractive` is true, so a prerender makes no API call, and the page loads its data one time (I-9).
- `HighlightedTextArea` catches a failed import of its JavaScript module, and works with no sync of the scroll, so the failed import does not end the circuit (I-14).
- The pages check a message type with `MessageType.Create`, so the error text of a name that breaks the rule is the text of the domain (I-19).
- The edit page of a template has a `NavigationLock`: before a navigation that loses the changes that are not saved, the page asks with the `confirm` function of the browser, and the browser asks before a reload or a close of the tab. A confirmed delete opens the list with no second question (I-21).
- The README says that the host sets an interactive render mode for the whole app, because a page sets no render mode (I-10).
- `HighlightedTextArea` keeps the scroll of the highlighted layer in step after each render, and both layers keep the space of a scrollbar (I-6). Before, the layer synced only on a scroll, and the scrollbar of the text area made its lines wrap at another width, so the caret was on another letter of the highlighted text.

### 0.16.0 (2026-12-02)

- Breaking: each component is sealed, also `TemplateEditPage` (D380). A host uses the pages and does not derive from them. A template editor still derives from the abstract `TemplateEditorBase`.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.12.0 (2026-12-01)

- Breaking: each page has `[Authorize(Policy = AdminUIPolicy.Name)]` of `MsgHatch.AdminUI` (D358). The host registers the policy, and its router uses `AuthorizeRouteView`.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the template list, view, and edit pages with the preview, and the editor extension point, with `AddMsgHatchTemplatesAdminUI`.

## MsgHatch.Templates.Api.Client

### 0.16.1 (2026-12-03)

- A connection that ends during the read of a response body gives `Errors.Unavailable` (G-4). Before, the `IOException` came out of the client.
- `UseTemplateQueriesApiClient` and `UseTemplateCommandsApiClient` each keep their own named options, so the two calls can give two base addresses (H-15). Before, the two calls changed one options instance, so both clients used the values of the last call. `IOptions<TemplateApiClientOptions>` gives only the options of `UseTemplateApiClient`, and `services.Configure<TemplateApiClientOptions>` changes only these options. So a host that set the values of `UseTemplateQueriesApiClient` or `UseTemplateCommandsApiClient` with `services.Configure` sets them with the parameter `configure` or in the section `TemplateApiClient`. Else the startup validation fails, for example with no `BaseAddress`.
- Each await of the client uses `ConfigureAwait(false)`, also in the generated code, so a desktop app that blocks its UI thread on a call of the client does not deadlock (X-3).

### 0.16.0 (2026-12-02)

- The client sends the `version` of a save as a JSON string, and reads a string or a number (D374). The API does not change.
- Breaking: `TemplateApiClientOptionsValidator` is internal, because only the setup methods build it (D380). The setup validates the options at the start, as before.
- Breaking: A `BaseAddress` with `http` fails the startup validation, except a loopback address, for example `http://localhost:5080/`, so a bearer token never goes as clear text over a network (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.9.0 (2026-11-26)

- The package compiles only the half of the internal error mapping that its generated HTTP calls use, so it has no code that it does not call. The API and the behavior do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constant `TemplateApiClientOptions.SectionName` is removed. `TemplateApiClientOptions.SectionKey` is `TemplateApiClient`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:TemplateApiClient`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.Extensions.Http` within the major 10 at the time of the pack, not on 10.0.14. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the HTTP client of the template management API with `UseTemplateApiClient`, with the preview of a template.

## MsgHatch.Templates.Api.Contracts

### 0.16.0 (2026-12-02)

- Breaking: the `version` of `TemplateSaveRequest`, `TemplateEntryResponse`, and `TemplateResponse` is a JSON string, for example `"638000000000000001"`, because a JavaScript client rounds a number above 2^53 (D374). A request can also give it as a number. The C# type stays `long`.
- Breaking: `TemplateEndpointJson` reads an enum value only as its name, so an integer, also an integer in a string, is invalid JSON and gives 400 (D385).
- `TemplatePartResponse` compares the items of its list in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, it compared the list by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the bodies of the template management API with their JSON context.

## MsgHatch.Templates.AspNetCore

### 0.18.0 (2026-12-04)

- An error of the new types `Errors.Unauthenticated` and `Errors.CredentialsUnavailable` of `MsgHatch.Domain` gives the status 503 with its `errorType` (D440). A 401 tells a client that the server refused its own token, so the credential errors of a channel never give 401.

### 0.16.1 (2026-12-03)

- A request body with the content type `application/json` and a charset that .NET does not know, for example `charset=bogus`, gives 415 and calls no service (H-10). Before, it gave 500.

### 0.16.0 (2026-12-02)

- Breaking: the template endpoints write the `version` of a template as a JSON string, and read a string or a number (D374).
- Breaking: A query with two `tenantId` values gives 400 `ValidationFailed` before `CanAccess`. Version 0.15.0 read them as one text with a comma (D385).
- Breaking: A request body has at most 8 MiB, and a larger body gives 413 before the route reads it. Kestrel allowed 30 MB (D385).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.15.0 (2026-12-02)

- Breaking: a route with the query value `tenantId` gives 403 `Rejected` when the host gives no `CanAccess` (D369). `MapMsgHatchTemplates` takes the last parameter `configure` with `TemplateEndpointOptions.CanAccess`, a function of the caller, the tenant or null, and a cancellation token, and a request with no `tenantId` runs as before, so a host with no tenants changes nothing. With a function, each request asks it, also a request with no tenant, and a refusal gives 403. A `tenantId` that is not valid gives 400 before the function.
- The problem details of a server error have one fixed `detail`: for `Unavailable`, `Exception`, and `SerializationFailed`, and for each error with an exception (D367). The message of such an error can have the text of an exception, for example a file path or a value of a key. Each other error keeps its message as the detail.
- When the host registers `ITenantSource`, a route asks its `ContainsAsync` for the query value `tenantId` before it resolves a keyed service (D370). A tenant that the source does not find gives 404 `NotFound`, so it makes no service and no file. An error of the source gives that error.

### 0.9.0 (2026-11-26)

- The package compiles only the half of the internal error mapping that gives the HTTP status of an error type, so it has no code that it does not call. The API and the behavior do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the HTTP endpoints of the template management API with the preview of a template, with `MapMsgHatchTemplates`.

## MsgHatch.Templates.Liquid.AdminUI

### 0.16.1 (2026-12-03)

- The Liquid editor tokenizes a text one time, merges the text spans and the HTML spans in one pass, and finds the issues of a text one time until the text changes (I-5). One keystroke in a Liquid email of 2,000 lines takes about 0.17 s, and no longer about 21 s.
- The Liquid editor shows the delimiters and the filter names in the colors `--bs-info-text-emphasis` and `--bs-success-text-emphasis` of Bootstrap, in place of `--bs-purple` and `--bs-teal`, which had a contrast of about 2.1:1 to 2.4:1. The new colors have enough contrast in the light and the dark mode (I-15, D266).
- The README says that the host sets an interactive render mode for the whole app, because a page sets no render mode (I-10).

### 0.16.0 (2026-12-02)

- Breaking: each component is sealed (D380). A host uses the pages and does not derive from them.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the Liquid template editor with `AddLiquidTemplateEditor`.

## MsgHatch.Templates.Liquid

### 0.19.0 (2026-12-04)

- The getter of `LiquidTemplates.Engine` and `LiquidTemplates.EngineWith` have `RequiresUnreferencedCode` and `RequiresDynamicCode` (D400), because the Liquid engine Fluid is not trim-safe. A host that runs the trim and AOT analyzers gets IL2026 and IL3050 at its call in its normal build, and not only IL2104 at publish. A host that does not trim gets no change, and no signature changes.

### 0.16.1 (2026-12-03)

- An exception of the .NET runtime in a filter, for example a number format that .NET refuses, gives `Errors.TemplateInvalid` with the name of the exception type (H-6). Before, it reached the caller as an exception of the payload code, so the inbox tried the message again. An exception of the payload code or of a template store still reaches the caller.
- A template reads the members of the value type of a dictionary of the payload, for example `{{ NotesByAuthor.Ann.Text }}` (H-12). Before, the value type was not a member type, so the template gave `Errors.TemplateInvalid`.

### 0.16.0 (2026-12-02)

- Breaking: a template reads the members of the types of the assembly of the payload only. Before, it read the members of each type that the payload reached, except the types of the namespaces `System`, for example a type of MsgHatch or of a library. `LiquidTemplates.EngineWith(assemblies)` adds the assemblies of the host (D385).
- A value of `assign` that is longer than 1,000,000 characters gives `Errors.TemplateInvalid`, also from a filter that Fluid does not limit, for example `escape` or `url_encode` (D386).
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.14.0 (2026-12-02)

- Breaking: the engine uses `Fluid.Core` 3 (D362). A template renders a value with no filter as Liquid does: a `DateTimeOffset` as `2030-03-04 18:00:00 +0000` (before: `2030-03-04 18:00:00Z`), a `DateOnly` as `2030-03-04` (before: `03/04/2030`), and `%Z` of the filter `date` as the name of the time zone, for example `UTC` (before: `+00:00`). A template that formats a date with the filter `date` or `format_date` and no `%Z` renders the same text.
- A captured text longer than 1,000,000 characters gives `Errors.TemplateInvalid`, also when the template does not write it (D361).
- A template renders the partials of the template store with `render` (D363, D364). A partial is a template of the message type `Partials` of `MsgHatch.Templates` 0.14.0, with the fallback of the store of the tenant, the company folder, and the default language. A missing partial gives `Errors.TemplateInvalid` at render, and a failed read of a template store gives the error of the store.
- Breaking: a text with an `include` tag gives `Errors.TemplateInvalid` at prepare and an issue at the check (D390). Before, an `include` tag and a `render` tag gave `Errors.TemplateInvalid` at render.

### 0.12.0 (2026-12-01)

- A render whose output is longer than 1,000,000 characters gives `Errors.TemplateInvalid` (D361). The engine limits no other memory of a render, so a template author is trusted as an operator of the host.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Fluid.Core` within the major 2 at the time of the pack, not on 2.41.1. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the Liquid template engine on Fluid with `LiquidTemplates.Engine`, with the template check and the render of a draft for the preview.

## MsgHatch.Templates

### 0.17.1 (2026-12-04)

- The log events hold the meaningless ids of their fact (D37). Each event of a template engine, a template store, the template queries, and the template commands (2000 to 2003, 2008 to 2020, 2023 to 2032) holds the `CompanyId` of the template scope, which is null for a template with no scope. A list of the store and of the queries (2014, 2015, 2017, 2018) holds the `MessageType` and the `CompanyId` of its filter. A list of the declared parts (2021, 2022) has no scope, and holds the `MessageType` of its filter. No event holds a template text or the message of an issue.

### 0.16.1 (2026-12-03)

- The placeholder generator reports `MSGHATCH001` for a containing type that is not `partial`, and its writer reads an `[Obsolete]` property with no warning (G-13). An edit that does not change a payload type takes the output of the generator from the cache, also in an error state (G-14).
- `EmbeddedResourceTemplateStore` keeps the names of its resources, and caches only the templates that it finds (H-7). Before, it cached each lookup of a missing template for the life of the process, so the cache grew with each company and language.
- The template selector compares the default language ordinally, as the stores do, so a request in `EN` with the default language `en` falls back to the templates in `en` (H-8). Before, it found no template on a store that is case-sensitive.
- The folder names of a tenant id and of a company id come from one string, with no string for each character (H-16). The names do not change.

### 0.16.0 (2026-12-02)

- Breaking: `FileTemplateOptionsValidator` is internal, because only `UseFileTemplates` builds it (D380). The setup validates the options at the start, as before.
- `UseTenantFileTemplates(rootPath)` selects a file store for each tenant on the escaped folder of the tenant id under the root (D385).
- `TemplatePartInfo` compares the items of its list in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, it compared the list by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.14.0 (2026-12-02)

- Breaking: the message type `Partials` is reserved for the partials of the template engines (D363). A registration of a template engine for a message type with this name fails at startup. `TemplatePartials` gives the type and the rule of the name of a partial.
- The template queries and commands accept the message type `Partials` with each valid part name (D365). A save or a check of a partial uses the check of the Liquid engine, and a host with no Liquid registration gets `Errors.NotFound`.

### 0.12.0 (2026-12-01)

- The scope folders take the escape of `.` as `%2E` from the shared escape of file names (D359). The folder names do not change.

### 0.8.0 (2026-11-26)

- Breaking: the constant `FileTemplateOptions.SectionName` is removed. `FileTemplateOptions.SectionKey` is `FileTemplates`, the key of the section under the root of `AddMsgHatch`, by default `MsgHatch:FileTemplates`. The section follows the root of `AddMsgHatch`, which the parameter `configSectionPath` of `MsgHatch.Domain` 0.8.0 sets. A host with the default root changes no setting.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.1.0 (2026-11-22)

- The first version: the template engine contract, the file, embedded, and tenant template stores, the template selector, the placeholder engine with its source generator, the template management API, and the sample payloads of the preview.
