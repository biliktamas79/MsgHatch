# MsgHatch.Api.Contracts

The HTTP contracts of the registry API and of the delivery API of [MsgHatch](https://github.com/biliktamas79/MsgHatch): the request and response bodies, their mappings to the types of `MsgHatch.Domain`, and their source-generated JSON contexts. It also has the error metadata of all MsgHatch HTTP APIs: `ErrorTypeBody` and its JSON context `ApiErrorJson`, and the JSON of the traffic hub: `TrafficHubJson`.

The endpoints of `MsgHatch.AspNetCore` and the client of `MsgHatch.Api.Client` share these bodies, so a host can also call the API with them and its own HTTP client. The package references `MsgHatch.Domain`, and has no HTTP concern, no setup method, and no options.

## Install

```shell
dotnet add package MsgHatch.Api.Contracts
```

## Traffic hub JSON

`TrafficHubJson` is the source-generated JSON of the messages of the traffic hub: `TrafficSecond` and the list of `TrafficScope` of `MsgHatch.Domain`, with camelCase names and the outcome of a try as text:

[//]: # (snippet: traffic)
```csharp
var json = JsonSerializer.Serialize(second, TrafficHubJson.Default.TrafficSecond);
```

It also reads an outcome as a number, which the default JSON protocol of SignalR writes. The client of `MsgHatch.Api.Client` puts it first in the resolver chain of its JSON protocol. A hub host with no reflection, for example a Native AOT host, puts it first in the `PayloadSerializerOptions` of its own JSON protocol of SignalR.
