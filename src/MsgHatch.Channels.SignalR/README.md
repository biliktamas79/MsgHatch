# MsgHatch.Channels.SignalR

The SignalR channel of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package has the SignalR composer, which puts a payload into a `SignalREnvelope<TPayload>`, and the transport, which sends the envelope through a SignalR hub of the host to a user, to the group of a company, or to the group of a tenant. Each SignalR name carries the tenant.

## Install

```shell
dotnet add package MsgHatch.Channels.SignalR
```

## Setup

A publisher host selects its hub. The setup method also calls `AddSignalR`:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseSignalR<NotificationHub>();
```

The hub of the host must add each connection to the group of the company of its user, and to the group of its tenant, because a connection in no group gets no company message and no tenant message. `SignalRGroups` gives the names of the groups. For example, a hub that reads the tenant and the company from the claims of the user:

[//]: # (snippet: hub)
```csharp
public override async Task OnConnectedAsync()
{
    var tenant = new TenantId(Context.User!.FindFirstValue("tenant")!);
    var company = new CompanyId(Context.User!.FindFirstValue("company")!);
    await Groups.AddToGroupAsync(Context.ConnectionId, SignalRGroups.ForTenant(tenant), Context.ConnectionAborted);
    await Groups.AddToGroupAsync(Context.ConnectionId, SignalRGroups.ForCompany(tenant, company), Context.ConnectionAborted);
    await base.OnConnectedAsync();
}
```

A router of the host sends a message to all connected users of the tenant of the message with the target kind `Tenant` and an empty target id. A host with no tenant uses `SignalRGroups.ForTenant(null)`, the group of all users. The package has no options of its own. The retries, the down state, and the test delivery of the channel `SignalR` come from the options of `MsgHatch.Domain`.

## Register a message type on the SignalR channel

In the payload builder of a message type, `AsSignalR(name, version, json)` registers the SignalR message of one payload type. The content type is `SignalR:{name}`, and the JSON type information of `SignalREnvelope<TPayload>` comes from a source-generated JSON context of the host. With no retry configuration, a message has 3 tries and expires after 5 minutes. The example app of the repository shows a complete registration: [`ExampleSetup.cs`](https://github.com/biliktamas79/MsgHatch/blob/main/examples/ExampleApp/ExampleSetup.cs).

## Health check

`WithSignalRHealthCheck` adds the health check of the SignalR channel with `WithChannelHealthCheck` of `MsgHatch.Domain` (D432): the registration `msghatch-channel-SignalR` with the options of the section `ChannelCheck:SignalR` under the root. Call it after `UseSignalR<THub>`, so the options of the check are next to the setup of the channel, for example `WithSignalRHealthCheck(options => options.DownStatus = HealthStatus.Unhealthy)`. The check gives the stored state of the channel, and checks the provider of an idle channel in the background (D437). The section "Health checks" of the README of `MsgHatch.Domain` has the results and the options.

## Version history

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
