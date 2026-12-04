# MsgHatch.Subscriptions.Caching.FusionCache

The FusionCache backend of the subscription cache of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The cache keeps the subscriptions of one owner and message type, so the subscription router reads the store less often. A write through the subscription store removes the entries of its owner. Each cache key carries the tenant.

With the cache on, a change that does not go through the subscription store, for example a direct database update, takes effect only after `ISubscriptionCache.InvalidateAsync` or after the expiration. With many instances, an invalidation reaches the other instances only through a FusionCache backplane.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Caching.FusionCache
```

## Setup

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseSubscriptions()
    .UseInMemorySubscriptionStore()
    .UseFusionSubscriptionCache();
```

`UseFusionSubscriptionCache` registers a named FusionCache of its own, so the FusionCache instances of the host do not change. Its second argument configures that FusionCache, for example with a backplane, which sends each invalidation to the other instances. With a distributed level of that FusionCache, for example Redis with a serializer, the backend keeps each list as the UTF-8 JSON bytes of the format of the cached subscriptions, so another instance reads it with no call of the store (D387). Each serializer of FusionCache writes these bytes as they are, so the host gives no serializer of a subscription. The key of each entry ends with the version of that format, for example `msghatch:sub:t:north:A:u:1:v1`, so two versions of the package never read the format of the other. While the memory level keeps the bytes of an entry, the backend reads them one time only. It binds `SubscriptionCacheOptions` from the section `SubscriptionCache` under the root of `AddMsgHatch`, by default `MsgHatch:SubscriptionCache`, and a value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseSubscriptions()
    .UseInMemorySubscriptionStore()
    .UseFusionSubscriptionCache(o => o.Expiration = TimeSpan.FromMinutes(5));
```

## Options

[//]: # (options: SubscriptionCacheOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Expiration` | `TimeSpan` | `00:01:00` | 1 second to 1 day. The time that the cache keeps the subscriptions of one owner and message type. |
| `KeyPrefix` | `string` | `msghatch:sub` | Required. The start of each cache key and tag. Only ASCII letters, digits, `:`, `_`, and `-`. |

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "SubscriptionCache": {
      "Expiration": "00:01:00",
      "KeyPrefix": "msghatch:sub"
    }
  }
}
```

## Logging

FusionCache 2 writes two log records at the level `Information` for each call of the cache, for example `GetOrSetAsync<T> call` and `GetOrSetAsync<T> return`. The subscription router reads the cache for each event that it routes, so these records can fill the log of a busy host. No option of FusionCache changes their level. This log filter of the host keeps only the warnings and the errors of FusionCache, for example a fail-safe activation:

[//]: # (snippet: logging)
```json
{
  "Logging": {
    "LogLevel": {
      "ZiggyCreatures.Caching.Fusion": "Warning"
    }
  }
}
```

## Version history

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.

### 0.16.1 (2026-12-03)

- Each entry gets the default entry options of the named FusionCache `MsgHatch.Subscriptions`, with the expiration of the cache options as its duration, for example a `Size` for a memory cache with a size limit (C-11). Before, each set on such a memory cache failed with `Unavailable`.

### 0.16.0 (2026-12-02)

- Breaking: the constructor of `FusionCacheSubscriptionBackend` also takes `ChannelSettingsJson`. `UseFusionSubscriptionCache` gives it.
- A distributed level of the named FusionCache keeps the subscriptions as the UTF-8 JSON bytes of the format of the cached subscriptions (D387). Another instance reads them with no call of the store. Before, the lists stayed out of the distributed level (D360). The key of each entry ends with `:v1`, the version of the format.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.12.0 (2026-12-01)

- The lists of subscriptions stay out of a distributed level of the named FusionCache (D360), because a general serializer reads the owner of a subscription back as the default level. A backplane still sends the invalidations to the other instances.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `ZiggyCreatures.FusionCache` within the major 2 at the time of the pack, not on 2.9.0. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the FusionCache backend of the subscription cache with `UseFusionSubscriptionCache`.
