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

## Version history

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
