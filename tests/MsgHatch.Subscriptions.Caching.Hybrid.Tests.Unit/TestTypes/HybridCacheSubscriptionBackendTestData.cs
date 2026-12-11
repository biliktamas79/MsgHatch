using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Subscriptions.Caching.Hybrid.DependencyInjection;
using MsgHatch.Subscriptions.Tests.Unit.Contracts;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Caching.Hybrid.Tests.Unit.TestTypes;

/// <summary>
/// A new real in-memory HybridCache of <c>UseHybridSubscriptionCache</c>, with the serializer of the entry. HybridCache
/// ends a local entry by the clock of its <c>MemoryCache</c>, not by the <see cref="TimeProvider"/> of DI, so the memory
/// cache gets the fake clock. A look into the cache is a read through the backend, which stores nothing on a miss.
/// </summary>
public sealed class HybridCacheSubscriptionBackendTestData : ISubscriptionCacheBackendTestData
{
    private readonly FakeTimeProvider _time = TestHost.NewFakeTime();
    private readonly ServiceProvider _services;
    private readonly List<ServiceProvider> _gated = [];

    public HybridCacheSubscriptionBackendTestData()
    {
        var services = TestHost.CreateServices();
        services.AddMemoryCache(o => o.Clock = new FakeSystemClock(_time));
        services.AddMsgHatch().AddScenarioMessages().UseHybridSubscriptionCache();
        _services = services.Build();
    }

    public ISubscriptionCacheBackend Backend => _services.GetRequiredService<ISubscriptionCacheBackend>();

    public async ValueTask<bool> ContainsAsync(string key, CancellationToken ct)
    {
        var found = new IReadOnlyList<Subscription>?[1];
        await Backend.TryGetManyAsync(new[] { key }, found, ct);
        return found[0] is not null;
    }

    public void Advance(TimeSpan time) => _time.Advance(time);

    public ISubscriptionCacheBackend WithGatedReads(CacheReadGate gate)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddScenarioMessages().UseHybridSubscriptionCache();
        services.AddSingleton<HybridCache>(new FakeHybridCache(gate));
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
    }

    private sealed class FakeSystemClock(TimeProvider time) : ISystemClock
    {
        public DateTimeOffset UtcNow => time.GetUtcNow();
    }
}
