using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Caching.Hybrid.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.Contracts;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Caching.Hybrid.Tests.Unit.TestTypes;

/// <summary>
/// A new real in-memory HybridCache of <c>UseHybridTenantCache</c>, with the serializer of the entry. HybridCache ends a
/// local entry by the clock of its <c>MemoryCache</c>, not by the <see cref="TimeProvider"/> of DI, so the memory cache gets
/// the fake clock.
/// </summary>
public sealed class HybridCacheTenantBackendTestData : ITenantCacheBackendTestData
{
    private readonly FakeTimeProvider _time = TestHost.NewFakeTime();
    private readonly ServiceProvider _services;

    public HybridCacheTenantBackendTestData()
    {
        var services = TestHost.CreateServices();
        services.AddMemoryCache(o => o.Clock = new FakeSystemClock(_time));
        services.AddMsgHatch().UseInMemoryStores().UseHybridTenantCache();
        _services = services.Build();
    }

    public HybridCache Cache => _services.GetRequiredService<HybridCache>();

    public void Advance(TimeSpan time) => _time.Advance(time);

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private sealed class FakeSystemClock(TimeProvider time) : ISystemClock
    {
        public DateTimeOffset UtcNow => time.GetUtcNow();
    }
}
