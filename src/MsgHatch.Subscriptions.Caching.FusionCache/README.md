# MsgHatch.Subscriptions.Caching.FusionCache

The FusionCache backend of the subscription cache of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The cache keeps the subscriptions of one owner and message type, so the subscription router reads the store less often. FusionCache reads and keeps one key in one call, so the backend runs the calls of the keys of one batch with at most 16 calls at the same time, and starts no more calls after a failed call. A write through the subscription store removes the entries of its owner. Each cache key carries the tenant.

With the cache on, a change that does not go through the subscription store, for example a direct database update, takes effect only after `ISubscriptionCache.InvalidateAsync` or after the expiration. With many instances, an invalidation reaches the other instances only through a FusionCache backplane.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Caching.FusionCache
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseSubscriptions()
    .UseInMemorySubscriptionStore()
    .UseFusionSubscriptionCache();
```

`UseFusionSubscriptionCache` registers a named FusionCache of its own, so the FusionCache instances of the host do not change. Its second argument configures that FusionCache, for example with a backplane, which sends each invalidation to the other instances. With a distributed level of that FusionCache, for example Redis with a serializer, the backend keeps each list as the UTF-8 JSON bytes of the format of the cached subscriptions, so another instance reads it with no call of the store. Each serializer of FusionCache writes these bytes as they are, so the host gives no serializer of a subscription. The key of each entry ends with the version of that format, for example `msghatch:sub:t:north:A:u:1:v1`, so two versions of the package never read the format of the other. While the memory level keeps the bytes of an entry, the backend reads them one time only. It binds `SubscriptionCacheOptions` from the section `SubscriptionCache` under the root of `AddMsgHatch`, by default `MsgHatch:SubscriptionCache`, and a value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseSubscriptions()
    .UseInMemorySubscriptionStore()
    .UseFusionSubscriptionCache(o => o.Expiration = TimeSpan.FromMinutes(5));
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

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions)
- [MsgHatch.Caching.FusionCache](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Caching.FusionCache)
- [MsgHatch.Subscriptions.Caching.Hybrid](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Caching.Hybrid)
