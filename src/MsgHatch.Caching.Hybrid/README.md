# MsgHatch.Caching.Hybrid

The HybridCache backend of the tenant cache of [MsgHatch](https://github.com/biliktamas79/MsgHatch). `MsgHatch` keeps the list of the stored tenants in the process by default. This package keeps it in HybridCache, so the host can add a distributed level such as Redis, and each process reads the list of that level after a miss.

## Install

```shell
dotnet add package MsgHatch.Caching.Hybrid
```

## Quick start

`UseHybridTenantCache` selects the backend, and registers HybridCache with the serializer of the cached tenants. A HybridCache that the host already registered stays. The host adds a distributed level with its own `IDistributedCache`, for example Redis.

[//]: # (snippet: setup)
```csharp
services.AddMsgHatch()
    .UseInMemoryStores()
    .UseStoredTenants()
    .UseHybridTenantCache();
```

A save or a delete through the tenant registry store removes the list. HybridCache has no backplane, so the memory level of another process keeps its list until its expiration. A host that needs a change in each process at once uses `MsgHatch.Caching.FusionCache` with a backplane.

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
- [MsgHatch.Caching.FusionCache](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Caching.FusionCache)
- [MsgHatch.Subscriptions.Caching.Hybrid](https://github.com/biliktamas79/MsgHatch/tree/main/src/MsgHatch.Subscriptions.Caching.Hybrid)
