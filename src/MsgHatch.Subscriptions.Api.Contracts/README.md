# MsgHatch.Subscriptions.Api.Contracts

The HTTP contracts of the subscription management API of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch): the request and response bodies, their mappings to the types of `MsgHatch.Subscriptions`, their source-generated JSON context, and `JsonChannelSettings` for the channel settings of a client with no settings type.

The endpoints of `MsgHatch.Subscriptions.AspNetCore` and the client of `MsgHatch.Subscriptions.Api.Client` share these bodies. The package has no HTTP concern, no setup method, and no options.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Api.Contracts
```

## Version history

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
