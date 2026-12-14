# MsgHatch.Subscriptions.Caching.Hybrid

The HybridCache backend of the subscription cache of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The cache keeps the subscriptions of one owner and message type, so the subscription router reads the store less often. HybridCache reads and keeps one key in one call, so the backend runs the calls of the keys of one batch with at most 16 calls at the same time, and starts no more calls after a failed call. A write through the subscription store removes the entries of its owner. Each cache key carries the tenant.

With the cache on, a change that does not go through the subscription store, for example a direct database update, takes effect only after `ISubscriptionCache.InvalidateAsync` or after the expiration. With many instances, the local level of HybridCache in another instance keeps its entry until its local expiration, so keep the expiration short.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Caching.Hybrid
```

## Quick start

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseSubscriptions()
    .UseInMemorySubscriptionStore()
    .UseHybridSubscriptionCache();
```

`UseHybridSubscriptionCache` also calls `AddHybridCache`. A HybridCache that the host already registered stays. It binds `SubscriptionCacheOptions` from the section `SubscriptionCache` under the root of `AddMsgHatch`, by default `MsgHatch:SubscriptionCache`, and a value from code wins over the configuration:

[//]: # (snippet: setup-code)
```csharp
services.AddMsgHatch()
    .UseSubscriptions()
    .UseInMemorySubscriptionStore()
    .UseHybridSubscriptionCache(o => o.Expiration = TimeSpan.FromMinutes(5));
```

With an `IDistributedCache` in the host, for example Redis, HybridCache also keeps the subscriptions in that distributed level, so another instance reads them with no call of the store. The setup gives HybridCache its own serializer of the cached subscriptions, which writes UTF-8 JSON with the channel settings of the registered settings types. The host registers no serializer. The key of each entry ends with the version of that format, for example `msghatch:sub:t:north:A:u:1:v1`, so two versions of the package never read the format of the other.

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
- [MsgHatch.Caching.Hybrid](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Caching.Hybrid)
- [MsgHatch.Subscriptions.Caching.FusionCache](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Caching.FusionCache)
