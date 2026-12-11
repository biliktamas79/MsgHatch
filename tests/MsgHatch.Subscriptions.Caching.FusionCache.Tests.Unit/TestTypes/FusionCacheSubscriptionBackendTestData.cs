using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Subscriptions.Caching.FusionCache.DependencyInjection;
using MsgHatch.Subscriptions.Tests.Unit.Contracts;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using NSubstitute;
using ZiggyCreatures.Caching.Fusion;

namespace MsgHatch.Subscriptions.Caching.FusionCache.Tests.Unit.TestTypes;

/// <summary>
/// A new real in-memory FusionCache with the name of the backend, and a look into it. FusionCache has no clock option,
/// and it calculates the end of an entry with the system clock. Its <c>MemoryCache</c> ends the entry by its own clock.
/// So that clock is a fake clock that starts at the system time, not at 2030-01-01. The key of an entry ends with the
/// version <c>:v1</c> of the format of the cached subscriptions (D387).
/// </summary>
public sealed class FusionCacheSubscriptionBackendTestData : ISubscriptionCacheBackendTestData
{
    private readonly FakeTimeProvider _time = new(TimeProvider.System.GetUtcNow());
    private readonly MemoryCache _memory;
    private readonly ServiceProvider _services;
    private readonly List<ServiceProvider> _gated = [];

    public FusionCacheSubscriptionBackendTestData()
    {
        _memory = new MemoryCache(new MemoryCacheOptions { Clock = new FakeSystemClock(_time) });
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddScenarioMessages().UseFusionSubscriptionCache(configureFusionCache: fusionCache => fusionCache.WithMemoryCache(_memory));
        _services = services.Build();
    }

    /// <summary>The name of the FusionCache of the subscriptions.</summary>
    public const string CacheName = "MsgHatch.Subscriptions";

    public ISubscriptionCacheBackend Backend => _services.GetRequiredService<ISubscriptionCacheBackend>();

    public async ValueTask<bool> ContainsAsync(string key, CancellationToken ct) =>
        (await _services.GetRequiredService<IFusionCacheProvider>().GetCache(CacheName).TryGetAsync<object>(key + ":v1", null, ct)).HasValue;

    public void Advance(TimeSpan time) => _time.Advance(time);

    public ISubscriptionCacheBackend WithGatedReads(CacheReadGate gate)
    {
        var cache = Substitute.For<IFusionCache>();
        cache.TryGetAsync<byte[]>(default!, default, default)
            .ReturnsForAnyArgs(call => new ValueTask<MaybeValue<byte[]>>(gate.ReadAsync<MaybeValue<byte[]>>(call.ArgAt<CancellationToken>(2))));
        var caches = Substitute.For<IFusionCacheProvider>();
        caches.GetCache(CacheName).Returns(cache);
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddScenarioMessages().UseFusionSubscriptionCache();
        services.AddSingleton(caches);
        var provider = services.Build();
        _gated.Add(provider);
        return provider.GetRequiredService<ISubscriptionCacheBackend>();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var gated in _gated)
        {
            await gated.DisposeAsync();
        }

        await _services.DisposeAsync();
        _memory.Dispose();
    }

    private sealed class FakeSystemClock(TimeProvider time) : ISystemClock
    {
        public DateTimeOffset UtcNow => time.GetUtcNow();
    }
}
