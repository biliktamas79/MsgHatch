using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Subscriptions.Caching.Hybrid.DependencyInjection;
using MsgHatch.Subscriptions.Tests.Unit.Contracts;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Subscriptions.Caching.Hybrid.Tests.Unit.TestTypes;

/// <summary>
/// A new real in-memory HybridCache of <c>UseHybridSubscriptionCache</c>, with the serializer of the entry, and a look
/// into it that stores nothing. HybridCache ends a local entry by the clock of its <c>MemoryCache</c>, not by the
/// <see cref="TimeProvider"/> of DI, so the memory cache gets the fake clock. The key of an entry ends with the version
/// <c>:v1</c> of the format of the cached subscriptions (D387).
/// </summary>
public sealed class HybridCacheSubscriptionBackendTestData : ISubscriptionCacheBackendTestData
{
    private static readonly HybridCacheEntryOptions _readOnly = new()
    {
        Flags = HybridCacheEntryFlags.DisableLocalCacheWrite | HybridCacheEntryFlags.DisableDistributedCacheWrite,
    };

    private readonly FakeTimeProvider _time = TestHost.NewFakeTime();
    private readonly ServiceProvider _services;

    public HybridCacheSubscriptionBackendTestData()
    {
        var services = TestHost.CreateServices();
        services.AddMemoryCache(o => o.Clock = new FakeSystemClock(_time));
        services.AddMsgHatch().AddScenarioMessages().UseHybridSubscriptionCache();
        _services = services.Build();
    }

    public HybridCache Cache => _services.GetRequiredService<HybridCache>();

    public async ValueTask<bool> ContainsAsync(string key, CancellationToken ct)
    {
        var factoryRan = false;
        await Cache.GetOrCreateAsync(
            key + ":v1",
            _ =>
            {
                factoryRan = true;
                return ValueTask.FromResult<HybridCacheSubscriptionEntry?>(null);
            },
            _readOnly,
            null,
            ct);
        return !factoryRan;
    }

    public void Advance(TimeSpan time) => _time.Advance(time);

    public ISubscriptionCacheBackend WithGatedReads(CacheReadGate gate)
    {
        var cache = Substitute.For<HybridCache>();
        cache.GetOrCreateAsync<Func<CancellationToken, ValueTask<HybridCacheSubscriptionEntry?>>, HybridCacheSubscriptionEntry?>(
                default!, default!, default!, default, default, default)
            .ReturnsForAnyArgs(call => new ValueTask<HybridCacheSubscriptionEntry?>(gate.ReadAsync<HybridCacheSubscriptionEntry?>(call.ArgAt<CancellationToken>(5))));
        return new HybridCacheSubscriptionBackend(cache);
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private sealed class FakeSystemClock(TimeProvider time) : ISystemClock
    {
        public DateTimeOffset UtcNow => time.GetUtcNow();
    }
}
