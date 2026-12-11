using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Caching.FusionCache.DependencyInjection;
using MsgHatch.Caching.FusionCache.Tests.Unit.TestTypes;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ZiggyCreatures.Caching.Fusion;

namespace MsgHatch.Caching.FusionCache.Tests.Unit;

/// <summary>The tenant cache backend on FusionCache (D413), with the use cases of <see cref="TenantCacheBackendTestsBase{TBackend}"/>.</summary>
public sealed class FusionCacheTenantBackendUnitTests : TenantCacheBackendTestsBase<ITenantCacheBackend>
{
    public FusionCacheTenantBackendUnitTests()
        : this(new FusionCacheTenantBackendTestData())
    {
    }

    private FusionCacheTenantBackendUnitTests(FusionCacheTenantBackendTestData testData)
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
    public async Task Operation_ExceptionOfFusionCache_GivesTheErrorOfItsKindForTheKeyOfTheFormat(string operation, bool cancelled, int expectedCode)
    {
        // Arrange
        var cache = AFusionCacheThatThrows(cancelled ? new OperationCanceledException() : new InvalidOperationException());
        var caches = Substitute.For<IFusionCacheProvider>();
        caches.GetCache(FusionCacheTenantBackendTestData.CacheName).Returns(cache);
        await using var services = AHostWith(caches);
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
        Assert.Equal(
            (operation, cancelled, (int?)expectedCode, "msghatch:tenants:v1"),
            (operation, cancelled, error?.Type.Code, (string?)cache.ReceivedCalls().Single(static call => call.GetMethodInfo().Name.EndsWith("Async", StringComparison.Ordinal)).GetArguments()[0]));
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
        services.AddMsgHatch().UseInMemoryStores()
            .UseFusionTenantCache(configureFusionCache: fusionCache => fusionCache.WithSerializer(new ReflectionJsonSerializer()).WithDistributedCache(shared));
        return services.Build();
    }

    private static ServiceProvider AHostWith(IFusionCacheProvider caches)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().UseInMemoryStores().UseFusionTenantCache();
        services.AddSingleton(caches);
        return services.Build();
    }

    private static IFusionCache AFusionCacheThatThrows(Exception exception)
    {
        var cache = Substitute.For<IFusionCache>();
        cache.TryGetAsync<byte[]>(default!, default, default).ThrowsAsyncForAnyArgs(exception);
        cache.SetAsync<byte[]>(default!, default!, default(FusionCacheEntryOptions), default, default).ThrowsAsyncForAnyArgs(exception);
        cache.RemoveAsync(default!, default(FusionCacheEntryOptions), default).ThrowsAsyncForAnyArgs(exception);
        return cache;
    }
}
