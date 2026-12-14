# MsgHatch.Caching.FusionCache

The FusionCache backend of the tenant cache of [MsgHatch](https://github.com/biliktamas79/MsgHatch). `MsgHatch` keeps the list of the stored tenants in the process by default. This package keeps it in the named FusionCache `MsgHatch.Tenants`, so the host can add a distributed level such as Redis and a backplane. With the backplane, a save or a delete in one process removes the list in each process.

## Install

```shell
dotnet add package MsgHatch.Caching.FusionCache
```

## Quick start

`UseFusionTenantCache` selects the backend, and registers the named FusionCache `MsgHatch.Tenants`. The FusionCache instances of the host do not change. The callback `configureFusionCache` adds a distributed level with its serializer, and a backplane, for example on Redis. The backend stores the list as bytes, so any serializer of FusionCache stores it.

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseInMemoryStores()
    .UseStoredTenants()
    .UseFusionTenantCache();
```

A save or a delete through the tenant registry store removes the list. With no backplane, the memory level of another process keeps its list until its expiration.

### Redis

MsgHatch references no Redis package. For a cache that all processes share, the host references the Redis distributed cache and the Redis backplane of FusionCache. In the callback `configureFusionCache`, it calls `WithSerializer` with a serializer of FusionCache, `WithDistributedCache` with the Redis cache, and `WithBackplane` with the Redis backplane. Each process then reads the list from its memory level, and a save or a delete in one process removes the list in each process at once. The expiration stays as the safety net, because a backplane message can get lost.

## Options

The options bind from the section `TenantCache` under the root of `AddMsgHatch`, by default `MsgHatch:TenantCache`:

[//]: # (snippet: options)
```json
{
  "MsgHatch": {
    "TenantCache": {
      "Expiration": "00:00:30",
      "KeyPrefix": "msghatch:tenants"
    }
  }
}
```

[//]: # (options: TenantCacheOptions)
| Option | Type | Default | Rule |
|---|---|---|---|
| `Expiration` | `TimeSpan` | `00:00:30` | 1 second to 1 hour. A change in another process with no shared cache counts after it. |
| `KeyPrefix` | `string` | `msghatch:tenants` | Letters, digits, `:`, `_`, and `-` only. The start of the cache key. |

## Links

- [MsgHatch on GitHub](https://github.com/biliktamas79/MsgHatch)
- [Design](https://github.com/biliktamas79/MsgHatch/blob/main/docs/design.md)
- [MsgHatch.Caching.Hybrid](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Caching.Hybrid)
- [MsgHatch.Subscriptions.Caching.FusionCache](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Caching.FusionCache)
