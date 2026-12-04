# MsgHatch.Caching.Hybrid

The HybridCache backend of the tenant cache of [MsgHatch](https://github.com/biliktamas79/MsgHatch) (D412, D413). `MsgHatch.Domain` keeps the list of the stored tenants in the process by default. This package keeps it in HybridCache, so the host can add a distributed level such as Redis, and each process reads the list of that level after a miss.

## Install

```shell
dotnet add package MsgHatch.Caching.Hybrid
```

## Setup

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

## Version history

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.
- A trimmed publish gives the warning IL2104 for `Microsoft.Extensions.Caching.Hybrid`, because the default JSON serializer of HybridCache uses reflection (D402). The setup method adds its own serializer for the entries of the package, so the entries do not use the default serializer.

### 0.17.1 (2026-12-04)

- Breaking: `HybridCacheTenantEntry` is now `HybridCacheTenantListEntry`, and the backend implements the new member names `TryGetTenantListAsync` and `SetTenantListAsync` of `ITenantCacheBackend`.

### 0.17.0 (2026-12-04)

- The first version: `HybridCacheTenantBackend` and `UseHybridTenantCache` (D413).
