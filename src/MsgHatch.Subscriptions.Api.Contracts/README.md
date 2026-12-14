# MsgHatch.Subscriptions.Api.Contracts

The HTTP contracts of the subscription management API of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch): the request and response bodies, their mappings to the types of `MsgHatch.Subscriptions`, their source-generated request and response JSON contexts, and `JsonChannelSettings` for the channel settings of a client with no settings type.

The endpoints of `MsgHatch.Subscriptions.AspNetCore` and the client of `MsgHatch.Subscriptions.Api.Client` share these bodies. The package has no HTTP concern, no setup method, and no options.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Api.Contracts
```

## Quick start

The package has no setup method. Add the package reference, and use its request and response bodies with the endpoints or the client of the same API.

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Subscriptions.Api.Client](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Api.Client)
- [MsgHatch.Subscriptions.AspNetCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.AspNetCore)
