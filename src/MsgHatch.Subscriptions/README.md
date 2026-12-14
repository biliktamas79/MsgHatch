# MsgHatch.Subscriptions

The subscription router of [MsgHatch](https://github.com/biliktamas79/MsgHatch). The package implements `IMessageRouter<TEvent>` of `MsgHatch` from managed subscriptions on three owner levels: the tenant, the company, and the user. It also has the subscription management API (`ISubscriptionQueries` and `ISubscriptionCommands`), the routing verifier (`IRoutingVerifier`), and the subscription cache wrapper.

The consumer gives the recipients through `IRecipientDirectory`: the users, the companies, their languages, and their addresses. `GetUsersAsync` and `GetCompaniesAsync` read many users or companies with one call, and leave out an unknown id with no error. A store package keeps the subscriptions.

## Install

```shell
dotnet add package MsgHatch.Subscriptions
```

A host with a database also adds a store package, for example `MsgHatch.Subscriptions.Data.Sqlite`.

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseSubscriptions()
    .UseRecipientDirectory<ShopRecipients>()
    .UseInMemorySubscriptionStore();
```

`UseSubscriptions` selects the subscription router for each message type with no router of its own. It registers the query, command, and verifier interfaces as scoped tenant services, each with a logging wrapper. `UseInMemorySubscriptionStore` is for a host with no database: it is not durable, and each tenant key has its own instance.

A message type of the subscription router gives the scope of an event with `WithScope`, for example `e => NotificationScope.ForUsers(e.CustomerIds)`, and can give test cases for the routing verifier with `WithTestEvent`. The verifier reads the store with the scope of each test event, as the routing of a real event does. A verification has at most 1,000 variations of a test case, a test user, and a language.

`UseSubscriptionQueries`, `UseSubscriptionCommands`, and `UseRoutingVerifier` select another implementation of an interface, for example the HTTP client of `MsgHatch.Subscriptions.Api.Client`. A cache package turns on the subscription cache, for example `UseHybridSubscriptionCache` of `MsgHatch.Subscriptions.Caching.Hybrid`.

The example app of the repository shows a complete registration: [`ExampleSetup.cs`](https://github.com/biliktamas79/MsgHatch/blob/main/examples/ExampleApp/ExampleSetup.cs). The subscription domain, with its merge rules and examples, is in [`docs/subscription-domain.md`](https://github.com/biliktamas79/MsgHatch/blob/main/docs/subscription-domain.md).

## Store and cache

A store package selects the subscription store with its own setup method, for example `UseSqliteSubscriptionStore` of `MsgHatch.Subscriptions.Data.Sqlite`. A host with its own store implements `ISubscriptionStore`, and selects it with `UseSubscriptionStore<TStore>()`. The store is a singleton tenant service: the store of one tenant key holds only the subscriptions of that tenant, and a constructor parameter of type `TenantKey` gets the key. Each method returns an error for a failure, and does not throw. The container disposes a store of the host with a dispose at the stop of the host, also through the logging and caching wrappers. The recipient directory is a service of the scope of each received message, so its logging wrapper forwards no dispose, and a directory of the host takes its disposable parts from the scope.

A cache package selects the cache backend and turns on the subscription cache, for example `UseHybridSubscriptionCache` of `MsgHatch.Subscriptions.Caching.Hybrid`. A host with its own backend implements `ISubscriptionCacheBackend`, a thread-safe singleton for all tenants, and selects it with `UseSubscriptionCache<TBackend>()`. `TryGetManyAsync` reads many keys with one call, and writes the subscriptions of each key, or null for a miss, at the position of the key. `SetManyAsync` keeps a list of `SubscriptionCacheEntry` values with one call. A backend uses the keys and the result positions of a read only until its task ends, so it awaits each read that it started, also after a failure or a cancel. The options bind from the section `SubscriptionCache` under the root of `AddMsgHatch`, by default `MsgHatch:SubscriptionCache`.

After a change of the subscription data outside the library, for example a direct database update, the host calls `ISubscriptionCache` of the tenant to clear the cache. A change through the subscription store needs no call. `ISubscriptionCache` is a tenant service, so it never clears the cache of another tenant.

The caching wrapper caches only `FindForDeliveryAsync`, the read of each event, with one entry for each tenant, message type, and owner. It reads the entries of the default owner, of each company, and of each user of an event with one backend call. A miss reads all missing owners with one store call, and keeps their entries with one backend call. The 2 reads of the management API go to the store below the cache: the read of the state of a message type, `GetMessageTypesAsync`, and the check of the conflicts of a create or an update. So a stale entry never decides a state or a conflict. A change through the store removes the entries of its owner by their tag, also after an error, an exception, or a cancel of the caller. A cancel of the caller during a cached read gives `OperationCancelled` with no store read and no warning. A read that started before a change removes the list that it set. An error of the backend never fails a call. With a distributed level such as Redis, and with a FusionCache backplane, a change in one process reaches the cache of each process.

```mermaid
flowchart TB
    router["Subscription router<br/>each event"] -- "FindForDeliveryAsync" --> logging
    queries["ISubscriptionQueries<br/>admin reads"] --> logging
    commands["ISubscriptionCommands<br/>admin writes"] --> logging
    logging["Logging wrapper"] --> caching["Caching wrapper<br/>one entry for each owner and message type"]
    caching -- "miss, admin read, write" --> store["ISubscriptionStore<br/>file, SQLite, EF Core, MongoDB"]
    caching -- "read many, set many, remove by tag" --> backend["ISubscriptionCacheBackend<br/>HybridCache, FusionCache"]
    backend -. "set by the host" .-> redis["Redis<br/>distributed level, backplane"]
```

## Traffic monitoring

With the traffic monitoring of `MsgHatch`, `UseSubscriptions` also selects the company of a user for the seconds of a company, in each order of the setup calls:

[//]: # (snippet: traffic)
```csharp
services.AddMsgHatch()
    .UseTrafficMonitoring()
    .UseSubscriptions()
    .UseRecipientDirectory<ShopRecipients>();
```

The monitor asks the resolver one time for each tenant of a closed second. The resolver reads `UserProfile.Company` of the users of these tries with one `GetUsersAsync` call to the recipient directory of the tenant, and keeps the company of a user that the directory finds for 10 minutes, for at most 10,000 users. A company target gives its own id, and an address target gives its id, which is the owner company, or no company for a default subscription. A directory error gives no company for the users of the call and one Warning with the event id 1138, and the next closed second asks again. A host with no directory gives no company for a user.

## Subscriptions for addresses

A default or company subscription with the recipients `SubscriptionRecipients.Addresses` sends one message to the fixed address lists of its settings, with no address from the directory. Its settings implement `IAddressListSettings` of `MsgHatch`, for example `EmailChannelSettings`, with at least one `To` address. A subscription with other recipients has no address in `To`, `Cc`, or `Bcc`, because each user would get a copy. A company subscription sends for each event that concerns the company, and a default subscription for each event. The route has the target `Addresses` with the id of the owner company, or an empty id for a default subscription, no address, and the template scope of the owner company. `docs/subscription-domain.md` of the repository has the rules and the examples.

## Performance

The benchmarks of the repository give these figures for version 0.28.2. They ran with BenchmarkDotNet 0.15.8 on .NET 10.0.16 in Release, on an AMD Ryzen AI 7 350 with 8 cores and Windows 11. The subscriptions and the user profiles are in memory before the measurement, and the store and the cache backend give results that they made before the measurement. So the figures show only the cost of MsgHatch. 1 KB is 1,024 B.

| Operation | Mean time | Per second | Allocated |
|---|---|---|---|
| `SubscriptionResolver.Resolve` of one event for 1 user of one company | 0.42 µs | 2,400,000 | 3.1 KB |
| `Resolve` for 100 users | 10.5 µs | 95,000 | 41.9 KB |
| `Resolve` for 10,000 users | 5,080 µs | 200 | 3,879 KB |
| `Resolve` for 100 users, each with a subscription of its own | 19.3 µs | 52,000 | 75.7 KB |
| `Resolve` for 10,000 users, each with a subscription of its own | 11,550 µs | 87 | 7,221 KB |
| A subscription lookup of one event, with a cache hit for the defaults, the company, and the user | 0.16 µs | 6,200,000 | 288 B |

The column "Per second" is 1 divided by the mean time, rounded to two significant digits. It is the number of operations that one thread completes in one second. The figure includes no real subscription store and no real cache backend. A host with a real store and a real cache backend gets fewer operations in one second.

The result of a resolution has one route and one trace for each user. Each further user allocates about 400 B, and about 750 B with a subscription of its own. A cache hit replaces the call of the subscription store, for example a database query. A real cache backend adds its own time to the lookup.

## Options

The options of the subscription cache are in the README of the cache package that the host selects, for example [MsgHatch.Subscriptions.Caching.Hybrid](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Caching.Hybrid).

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Subscriptions.AspNetCore](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.AspNetCore)
- [MsgHatch.Subscriptions.Api.Client](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Api.Client)
- [MsgHatch.Subscriptions.Data.Sqlite](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Data.Sqlite)
- [MsgHatch.Subscriptions.Caching.Hybrid](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Caching.Hybrid)
