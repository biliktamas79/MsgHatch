# MsgHatch.Channels.Broker

The message broker channel of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package has the broker composer, which puts a payload into a `BrokerEnvelope<TPayload>`, the broker transport, and the `IBrokerClient` contract. A client package publishes the message: `MsgHatch.Channels.Broker.Wolverine`, `MsgHatch.Channels.Broker.AmazonSns`, or a client of the host.

## Install

```shell
dotnet add package MsgHatch.Channels.Broker
```

A host that publishes the messages also adds a client package, for example `MsgHatch.Channels.Broker.AmazonSns`.

## Setup

A publisher host selects a broker client. A client package has its own setup method, for example `UseAmazonSnsBroker`. A client of the host implements `IBrokerClient`:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseBrokerClient<KafkaBrokerClient>();
```

`UseBrokerClient` also selects the broker transport, with a logging wrapper for the client and the transport. The package has no options of its own. The retries, the down state, and the test delivery of the channel `Broker` come from the options of `MsgHatch.Domain`.

## Register a message type on the broker channel

In the payload builder of a message type, `AsBroker(name, version, json)` registers the broker message of one payload type. The content type is `Broker:{name}`, and the JSON type information of `BrokerEnvelope<TPayload>` comes from a source-generated JSON context of the host. A broker message has no expiry by default. The example app of the repository shows a complete registration: [`ExampleSetup.cs`](https://github.com/biliktamas79/MsgHatch/blob/main/examples/ExampleApp/ExampleSetup.cs).

## Health check

`WithBrokerHealthCheck` adds the health check of the broker channel with `WithChannelHealthCheck` of `MsgHatch.Domain` (D432): the registration `msghatch-channel-Broker` with the options of the section `ChannelCheck:Broker` under the root. Call it after the setup method of the broker client, for example `UseWolverineBroker`, so the options of the check are next to the setup of the channel, for example `WithBrokerHealthCheck(options => options.DownStatus = HealthStatus.Unhealthy)`. The check gives the stored state of the channel, and checks the provider of an idle channel in the background (D437). The section "Health checks" of the README of `MsgHatch.Domain` has the results and the options.

## Version history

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
