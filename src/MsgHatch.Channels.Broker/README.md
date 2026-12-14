# MsgHatch.Channels.Broker

The message broker channel of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package has the broker composer, which puts a payload into a `BrokerEnvelope<TPayload>`, the broker transport, and the `IBrokerClient` contract. A client package publishes the message: `MsgHatch.Channels.Broker.Wolverine`, `MsgHatch.Channels.Broker.AmazonSns`, or a client of the host.

## Install

```shell
dotnet add package MsgHatch.Channels.Broker
```

A host that publishes the messages also adds a client package, for example `MsgHatch.Channels.Broker.AmazonSns`.

## Quick start

A publisher host selects a broker client. A client package has its own setup method, for example `UseAmazonSnsBroker`. A client of the host implements `IBrokerClient`:

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseBrokerClient<KafkaBrokerClient>();
```

`UseBrokerClient` also selects the broker transport, with a logging wrapper for the client and the transport. The container disposes the client of the host one time at the stop of the host, with logging on and with logging off: the wrapper forwards `Dispose` and `DisposeAsync` to the client. A client with only `IAsyncDisposable` throws `InvalidOperationException` at a sync dispose of the provider. The package has no options of its own. The retries, the down state, and the test delivery of the channel `Broker` come from the options of `MsgHatch`.

## Register a message type on the broker channel

In the payload builder of a message type, `AsBroker(name, version, json)` registers the broker message of one payload type. The content type is `Broker:{name}`, and the JSON type information of `BrokerEnvelope<TPayload>` comes from a source-generated JSON context of the host. A broker message has no expiry by default. The example app of the repository shows a complete registration: [`ExampleSetup.cs`](https://github.com/biliktamas79/MsgHatch/blob/main/examples/ExampleApp/ExampleSetup.cs).

## Health check

`WithBrokerHealthCheck` adds the health check of the broker channel with `WithChannelHealthCheck` of `MsgHatch`: the registration `msghatch-channel-Broker` with the options of the section `ChannelCheck:Broker` under the root. Call it after the setup method of the broker client, for example `UseWolverineBroker`, so the options of the check are next to the setup of the channel, for example `WithBrokerHealthCheck(options => options.DownStatus = HealthStatus.Unhealthy)`. The check gives the stored state of the channel, and checks the provider of an idle channel in the background. The section "Health checks" of the README of `MsgHatch` has the results and the options.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Channels.Broker.Wolverine](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Broker.Wolverine)
- [MsgHatch.Channels.Broker.AmazonSns](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Channels.Broker.AmazonSns)
