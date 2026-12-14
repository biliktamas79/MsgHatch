# MsgHatch.Api.Contracts

The HTTP contracts of the registry API and of the delivery API of [MsgHatch](https://github.com/biliktamas79/MsgHatch): the request and response bodies, their mappings to the types of `MsgHatch`, and their source-generated JSON contexts: a request context and a response context for each API. It also has the error metadata of all MsgHatch HTTP APIs: `FailureTypeBody` and its JSON context `ApiErrorJson`, and the JSON of the traffic hub: `TrafficHubJson`.

The endpoints of `MsgHatch.AspNetCore` and the client of `MsgHatch.Api.Client` share these bodies, so a host can also call the API with them and its own HTTP client. The package references `MsgHatch`, and has no HTTP concern, no setup method, and no options.

## Install

```shell
dotnet add package MsgHatch.Api.Contracts
```

## Quick start

`TrafficHubJson` is the source-generated JSON of the messages of the traffic hub: the body records `TrafficSecondResponse` and the list of `TrafficScopeResponse`, with camelCase names and the outcome of a try as text:

[//]: # (snippet: traffic)
```csharp
var json = JsonSerializer.Serialize(second, TrafficHubJson.Default.TrafficSecondResponse);
```

It is a response context: it reads an unknown outcome as the value -1. The member of the outcome has its converter, so the default JSON protocol of SignalR also writes the outcome as text. The client of `MsgHatch.Api.Client` puts the context first in the resolver chain of its JSON protocol. A hub host with no reflection, for example a Native AOT host, puts it first in the `PayloadSerializerOptions` of its own JSON protocol of SignalR.

## Request and response JSON

A request context, for example `DeliveryRequestJson`, refuses a member that its record does not have, and an enum value that has no name. A response context, for example `DeliveryResponseJson`, ignores an unknown member, and reads an unknown name of an enum as the value -1. So a client of an older version reads the response of a newer server. An unknown name of a flags enum keeps the known flags. Both contexts refuse an enum as a number.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Api.Client](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Api.Client)
- [MsgHatch.AspNetCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.AspNetCore)
