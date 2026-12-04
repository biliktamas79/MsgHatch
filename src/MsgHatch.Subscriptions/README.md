# MsgHatch.Subscriptions

The subscription router of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package implements `IMessageRouter<TEvent>` of `MsgHatch.Domain` from managed subscriptions on three owner levels: the tenant, the company, and the user. It also has the subscription management API (`ISubscriptionQueries` and `ISubscriptionCommands`), the routing verifier (`IRoutingVerifier`), and the subscription cache wrapper.

The consumer gives the recipients through `IRecipientDirectory`: the users, the companies, their languages, and their addresses. A store package keeps the subscriptions.

## Install

```shell
dotnet add package MsgHatch.Subscriptions
```

A host with a database also adds a store package, for example `MsgHatch.Subscriptions.Data.Sqlite`.

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseSubscriptions()
    .UseRecipientDirectory<ShopRecipients>()
    .UseInMemorySubscriptionStore();
```

`UseSubscriptions` selects the subscription router for each message type with no router of its own. It registers the query, command, and verifier interfaces as scoped tenant services, each with a logging wrapper. `UseInMemorySubscriptionStore` is for a host with no database: it is not durable, and each tenant key has its own instance.

A message type of the subscription router gives the scope of an event with `WithScope`, for example `e => NotificationScope.ForUsers(e.CustomerIds)`, and can give test cases for the routing verifier with `WithTestEvent`.

`UseSubscriptionQueries`, `UseSubscriptionCommands`, and `UseRoutingVerifier` select another implementation of an interface, for example the HTTP client of `MsgHatch.Subscriptions.Api.Client`. A cache package turns on the subscription cache, for example `UseHybridSubscriptionCache` of `MsgHatch.Subscriptions.Caching.Hybrid`.

The example app of the repository shows a complete registration: [`ExampleSetup.cs`](https://github.com/biliktamas79/MsgHatch/blob/main/examples/ExampleApp/ExampleSetup.cs). The subscription domain, with its merge rules and examples, is in [`docs/subscription-domain.md`](https://github.com/biliktamas79/MsgHatch/blob/main/docs/subscription-domain.md).

## Store and cache

A store package selects the subscription store with its own setup method, for example `UseSqliteSubscriptionStore` of `MsgHatch.Subscriptions.Data.Sqlite`. A host with its own store implements `ISubscriptionStore`, and selects it with `UseSubscriptionStore<TStore>()`. The store is a singleton tenant service: the store of one tenant key holds only the subscriptions of that tenant, and a constructor parameter of type `TenantKey` gets the key. Each method returns an error for a failure, and does not throw.

A cache package selects the cache backend and turns on the subscription cache, for example `UseHybridSubscriptionCache` of `MsgHatch.Subscriptions.Caching.Hybrid`. A host with its own backend implements `ISubscriptionCacheBackend`, a thread-safe singleton for all tenants, and selects it with `UseSubscriptionCache<TBackend>()`. The options bind from the section `SubscriptionCache` under the root of `AddMsgHatch`, by default `MsgHatch:SubscriptionCache`.

After a change of the subscription data outside the library, for example a direct database update, the host calls `ISubscriptionCache` of the tenant to clear the cache. A change through the subscription store needs no call. `ISubscriptionCache` is a tenant service, so it never clears the cache of another tenant.

The caching wrapper caches only `FindForDeliveryAsync`, the read of each event, with one entry for each tenant, message type, and owner. A miss reads all missing owners with one store call. The reads of the management API go to the store. A change through the store removes the entries of its owner by their tag. A read that started before a change removes the list that it set. An error of the backend never fails a call. With a distributed level such as Redis, and with a FusionCache backplane, a change in one process reaches the cache of each process.

```mermaid
flowchart TB
    router["Subscription router<br/>each event"] -- "FindForDeliveryAsync" --> logging
    queries["ISubscriptionQueries<br/>admin reads"] --> logging
    commands["ISubscriptionCommands<br/>admin writes"] --> logging
    logging["Logging wrapper"] --> caching["Caching wrapper<br/>one entry for each owner and message type"]
    caching -- "miss, admin read, write" --> store["ISubscriptionStore<br/>file, SQLite, EF Core, MongoDB"]
    caching -- "get, set, remove by tag" --> backend["ISubscriptionCacheBackend<br/>HybridCache, FusionCache"]
    backend -. "set by the host" .-> redis["Redis<br/>distributed level, backplane"]
```

## Traffic monitoring

With the traffic monitoring of `MsgHatch.Domain`, `UseSubscriptions` also selects the company of a user for the seconds of a company, in each order of the setup calls:

[//]: # (snippet: traffic)
```csharp
services.AddMsgHatch()
    .UseTrafficMonitoring()
    .UseSubscriptions()
    .UseRecipientDirectory<ShopRecipients>();
```

The monitor then reads `UserProfile.Company` of a user from the recipient directory of the tenant, and keeps the company of a user that the directory finds for 10 minutes, for at most 10,000 users. A company target gives its own id, and an address target gives its id, which is the owner company, or no company for a default subscription. A directory error gives no company and one Warning with the event id 1138, and the next closed second asks again. A host with no directory gives no company for a user.

## Subscriptions for addresses

A default or company subscription with the recipients `SubscriptionRecipients.Addresses` sends one message to the fixed address lists of its settings, with no address from the directory (D351). Its settings implement `IAddressListSettings` of `MsgHatch.Domain`, for example `EmailChannelSettings`, with at least one `To` address. A subscription with other recipients has no address in `To`, `Cc`, or `Bcc`, because each user would get a copy. A company subscription sends for each event that concerns the company, and a default subscription for each event. The route has the target `Addresses` with the id of the owner company, or an empty id for a default subscription, no address, and the template scope of the owner company (D352). `docs/subscription-domain.md` of the repository has the rules and the examples.

## Performance

The benchmarks of the repository give these figures for version 0.16.1. They ran with BenchmarkDotNet 0.15.8 on .NET 10.0.15 in Release, on an AMD Ryzen AI 7 350 with 8 cores and Windows 11. The subscriptions and the user profiles are in memory before the measurement, and the store and the cache backend give results that they made before the measurement. So the figures show only the cost of MsgHatch. 1 KB is 1,024 B.

| Operation | Mean time | Per second | Allocated |
|---|---|---|---|
| `SubscriptionResolver.Resolve` of one event for 1 user of one company | 0.41 µs | 2,400,000 | 3.1 KB |
| `Resolve` for 100 users | 12.0 µs | 83,000 | 41.9 KB |
| `Resolve` for 10,000 users | 5,210 µs | 190 | 3,879 KB |
| `Resolve` for 100 users, each with a subscription of its own | 21.4 µs | 47,000 | 75.7 KB |
| `Resolve` for 10,000 users, each with a subscription of its own | 11,530 µs | 87 | 7,221 KB |
| A subscription lookup of one event, with a cache hit for the defaults, the company, and the user | 0.18 µs | 5,600,000 | 288 B |

The column "Per second" is 1 divided by the mean time, rounded to two significant digits. It is the number of operations that one thread completes in one second. The figure includes no real subscription store and no real cache backend. A host with a real store and a real cache backend gets fewer operations in one second.

The result of a resolution has one route and one trace for each user. Each further user allocates about 400 B, and about 750 B with a subscription of its own. A cache hit replaces the call of the subscription store, for example a database query. A real cache backend adds its own time to the lookup.

## Version history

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
