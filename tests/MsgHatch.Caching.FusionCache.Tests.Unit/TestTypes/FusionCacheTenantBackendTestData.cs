using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Caching.FusionCache.DependencyInjection;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;
using ZiggyCreatures.Caching.Fusion;

namespace MsgHatch.Caching.FusionCache.Tests.Unit.TestTypes;

/// <summary>
/// A new named FusionCache of the tenants on a memory cache with a fake clock. FusionCache sets the absolute expiration of a
/// memory entry from the system clock, so the fake clock starts at the system time, and an advance of it ends the entry.
/// </summary>
public sealed class FusionCacheTenantBackendTestData : ITenantCacheBackendTestData
{
    private readonly FakeTimeProvider _time = new(TimeProvider.System.GetUtcNow());
    private readonly MemoryCache _memory;
    private readonly ServiceProvider _services;

    public FusionCacheTenantBackendTestData()
    {
        _memory = new MemoryCache(new MemoryCacheOptions { Clock = new FakeSystemClock(_time) });
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseFusionTenantCache(configureFusionCache: fusionCache => fusionCache.WithMemoryCache(_memory));
        _services = services.Build();
    }

    /// <summary>The name of the FusionCache of the tenants.</summary>
    public const string CacheName = "MsgHatch.Tenants";

    public ITenantCacheBackend Backend => _services.GetRequiredService<ITenantCacheBackend>();

    public void Advance(TimeSpan time) => _time.Advance(time);

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        _memory.Dispose();
    }

    private sealed class FakeSystemClock(TimeProvider time) : ISystemClock
    {
        public DateTimeOffset UtcNow => time.GetUtcNow();
    }
}
