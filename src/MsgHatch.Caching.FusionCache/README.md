# MsgHatch.Caching.FusionCache

The FusionCache backend of the tenant cache of [MsgHatch](https://github.com/biliktamas79/MsgHatch) (D412, D413). `MsgHatch.Domain` keeps the list of the stored tenants in the process by default. This package keeps it in the named FusionCache `MsgHatch.Tenants`, so the host can add a distributed level such as Redis and a backplane. With the backplane, a save or a delete in one process removes the list in each process.

## Install

```shell
dotnet add package MsgHatch.Caching.FusionCache
```

## Setup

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

## Version history

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.

### 0.17.1 (2026-12-04)

- The backend implements the new member names `TryGetTenantListAsync` and `SetTenantListAsync` of `ITenantCacheBackend`.
- The README describes the setup with Redis.

### 0.17.0 (2026-12-04)

- The first version: `FusionCacheTenantBackend` and `UseFusionTenantCache` (D413).
