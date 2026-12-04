using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Tests.Unit.Contracts;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace MsgHatch.Domain.Tests.Unit.Caching;

/// <summary>The default backend of the tenant cache (D412), which <c>UseStoredTenants</c> registers.</summary>
public sealed class InMemoryTenantCacheBackendUnitTests : TenantCacheBackendTestsBase<ITenantCacheBackend>
{
    public InMemoryTenantCacheBackendUnitTests()
        : this(new InMemoryTenantCacheBackendTestData())
    {
    }

    private InMemoryTenantCacheBackendUnitTests(InMemoryTenantCacheBackendTestData testData)
        : base(testData.Backend, testData)
    {
    }
}

/// <summary>The default backend of a host with <c>UseStoredTenants</c>, on a fake clock.</summary>
public sealed class InMemoryTenantCacheBackendTestData : ITenantCacheBackendTestData
{
    private readonly FakeTimeProvider _time = TestHost.NewFakeTime();
    private readonly ServiceProvider _provider;

    public InMemoryTenantCacheBackendTestData()
    {
        var services = TestHost.CreateServices(_time);
        services.AddMsgHatch(static o => o.EnableLogging = false).UseInMemoryStores().UseStoredTenants();
        _provider = services.Build();
        Backend = _provider.GetRequiredService<ITenantCacheBackend>();
    }

    public ITenantCacheBackend Backend { get; }

    public void Advance(TimeSpan time) => _time.Advance(time);

    public ValueTask DisposeAsync() => _provider.DisposeAsync();
}
