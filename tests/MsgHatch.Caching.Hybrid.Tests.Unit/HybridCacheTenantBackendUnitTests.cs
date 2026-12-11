using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Caching.Hybrid.DependencyInjection;
using MsgHatch.Caching.Hybrid.Tests.Unit.TestTypes;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Caching.Hybrid.Tests.Unit;

/// <summary>The tenant cache backend on HybridCache (D413), with the use cases of <see cref="TenantCacheBackendTestsBase{TBackend}"/>.</summary>
public sealed class HybridCacheTenantBackendUnitTests : TenantCacheBackendTestsBase<ITenantCacheBackend>
{
    public HybridCacheTenantBackendUnitTests()
        : this(new HybridCacheTenantBackendTestData())
    {
    }

    private HybridCacheTenantBackendUnitTests(HybridCacheTenantBackendTestData testData)
        : base(testData.Backend, testData)
    {
    }

    public static TheoryData<string, bool, int> ExceptionRows => new()
    {
        { nameof(ITenantCacheBackend.TryGetTenantListAsync), false, 503 },
        { nameof(ITenantCacheBackend.SetTenantListAsync), false, 503 },
        { nameof(ITenantCacheBackend.RemoveAsync), false, 503 },
        { nameof(ITenantCacheBackend.TryGetTenantListAsync), true, 460 },
        { nameof(ITenantCacheBackend.SetTenantListAsync), true, 460 },
        { nameof(ITenantCacheBackend.RemoveAsync), true, 460 },
    };

    [Theory]
    [MemberData(nameof(ExceptionRows))]
    public async Task Operation_ExceptionOfHybridCache_GivesTheErrorOfItsKindForTheKeyOfTheFormat(string operation, bool cancelled, int expectedCode)
    {
        // Arrange
        var cache = new ThrowingHybridCache(cancelled ? new OperationCanceledException() : new InvalidOperationException());
        await using var services = AHostWith(cache);
        var backend = services.GetRequiredService<ITenantCacheBackend>();
        var ct = new CancellationToken(cancelled);

        // Act
        var error = operation switch
        {
            nameof(ITenantCacheBackend.TryGetTenantListAsync) => (await backend.TryGetTenantListAsync(Key, ct)).Failure,
            nameof(ITenantCacheBackend.SetTenantListAsync) => await backend.SetTenantListAsync(Key, [], Expiration, ct),
            _ => await backend.RemoveAsync(Key, ct),
        };

        // Assert
        Assert.Equal((operation, cancelled, (int?)expectedCode, "msghatch:tenants:v1"), (operation, cancelled, error?.Type.Code, cache.Keys.Single()));
    }

    [Fact]
    public async Task TryGetAsync_ListOfAnotherInstanceOnADistributedCache_ReadsItWhole_D413()
    {
        // Arrange
        var shared = new SharedDistributedCache();
        await using var first = AHostOn(shared);
        await using var second = AHostOn(shared);
        await first.GetRequiredService<ITenantCacheBackend>().SetTenantListAsync(Key, TwoTenants, Expiration, Ct);

        // Act
        var cached = await second.GetRequiredService<ITenantCacheBackend>().TryGetTenantListAsync(Key, Ct);

        // Assert
        Assert.Equal(TwoTenants, cached.Value);
    }

    private static ServiceProvider AHostOn(IDistributedCache shared)
    {
        var services = TestHost.CreateServices();
        services.AddSingleton(shared);
        services.AddMsgHatch().UseInMemoryStores().UseHybridTenantCache();
        return services.Build();
    }

    private static ServiceProvider AHostWith(HybridCache cache)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseHybridTenantCache();
        services.AddSingleton(cache);
        return services.Build();
    }
}
