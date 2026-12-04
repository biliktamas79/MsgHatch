# MsgHatch.Subscriptions.Caching.Hybrid

The HybridCache backend of the subscription cache of [MsgHatch.Subscriptions](https://github.com/biliktamas79/MsgHatch). The cache keeps the subscriptions of one owner and message type, so the subscription router reads the store less often. A write through the subscription store removes the entries of its owner. Each cache key carries the tenant.

With the cache on, a change that does not go through the subscription store, for example a direct database update, takes effect only after `ISubscriptionCache.InvalidateAsync` or after the expiration. With many instances, the local level of HybridCache in another instance keeps its entry until its local expiration, so keep the expiration short.

## Install

```shell
dotnet add package MsgHatch.Subscriptions.Caching.Hybrid
```

## Setup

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

With an `IDistributedCache` in the host, for example Redis, HybridCache also keeps the subscriptions in that distributed level, so another instance reads them with no call of the store (D387). The setup gives HybridCache its own serializer of the cached subscriptions, which writes UTF-8 JSON with the channel settings of the registered settings types. The host registers no serializer. The key of each entry ends with the version of that format, for example `msghatch:sub:t:north:A:u:1:v1`, so two versions of the package never read the format of the other.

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

## Version history

### 0.19.0 (2026-12-04)

- The package sets `IsAotCompatible` (D399). So the trim and AOT analyzers check its code in each build, and each warning is an error. A host can publish the package trimmed or with native AOT. The API does not change.
- A trimmed publish gives the warning IL2104 for `Microsoft.Extensions.Caching.Hybrid`, because the default JSON serializer of HybridCache uses reflection (D402). The setup method adds its own serializer for the entries of the package, so the entries do not use the default serializer.

### 0.16.0 (2026-12-02)

- A distributed level of HybridCache keeps the subscriptions in the format of the cached subscriptions, with the serializer of the setup (D387). Another instance reads them with no call of the store. Before, the entry wrote an empty object for the distributed level, and each instance read the store (D360). The key of each entry ends with `:v1`, the version of the format, so the entries of an older version are misses.
- `HybridCacheSubscriptionEntry` compares the items of its list in `Equals` and `GetHashCode`, so two values with equal items are equal (D388). Before, it compared the list by reference. The generator `Equatable.Generator` writes the code at compile time, so the package has no new dependency.
- The texts of the errors, the exceptions, and the options and setup failures state the rule that a value breaks, or the cause of the failure (D397). They give the data to find and fix the fault, for example the limit and the actual length, or the id of the message. The error codes do not change.

### 0.12.0 (2026-12-01)

- `HybridCacheSubscriptionEntry` replaces the default JSON of HybridCache with an empty object (D360). The default JSON read a subscription back with the default level as its owner and with no ids, so another instance on a distributed cache routed with a changed subscription. Now that instance reads a miss and asks the store. A serializer of the entry that the host registers still works.

### 0.7.1 (2026-11-26)

- The package has the MsgHatch icon. The code and the API do not change.

### 0.2.1 (2026-11-24)

- The package depends on the latest stable version of `Microsoft.Extensions.Caching.Hybrid` within the major 10 at the time of the pack, not on 10.11.0. The API does not change.

### 0.1.0 (2026-11-22)

- The first version: the HybridCache backend of the subscription cache with `UseHybridSubscriptionCache`.
