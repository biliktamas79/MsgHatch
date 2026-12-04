using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Caching.Hybrid.DependencyInjection;
using MsgHatch.Caching.Hybrid.Tests.Unit.TestTypes;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Tests.Unit.Contracts;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MsgHatch.Caching.Hybrid.Tests.Unit;

/// <summary>The tenant cache backend on HybridCache (D413), with the use cases of <see cref="TenantCacheBackendTestsBase{TBackend}"/>.</summary>
public sealed class HybridCacheTenantBackendUnitTests : TenantCacheBackendTestsBase<HybridCacheTenantBackend>
{
    public HybridCacheTenantBackendUnitTests()
        : this(new HybridCacheTenantBackendTestData())
    {
    }

    private HybridCacheTenantBackendUnitTests(HybridCacheTenantBackendTestData testData)
        : base(new HybridCacheTenantBackend(testData.Cache), testData)
    {
    }

    public static TheoryData<string, bool, int> ExceptionRows => new()
    {
        { nameof(ITenantCacheBackend.TryGetAsync), false, 503 },
        { nameof(ITenantCacheBackend.SetAsync), false, 503 },
        { nameof(ITenantCacheBackend.RemoveAsync), false, 503 },
        { nameof(ITenantCacheBackend.TryGetAsync), true, 460 },
        { nameof(ITenantCacheBackend.SetAsync), true, 460 },
        { nameof(ITenantCacheBackend.RemoveAsync), true, 460 },
    };

    [Theory]
    [MemberData(nameof(ExceptionRows))]
    public async Task Operation_ExceptionOfHybridCache_GivesTheErrorOfItsKindForTheKeyOfTheFormat(string operation, bool cancelled, int expectedCode)
    {
        // Arrange
        var cache = AHybridCacheThatThrows(cancelled ? new OperationCanceledException() : new InvalidOperationException());
        var backend = new HybridCacheTenantBackend(cache);
        var ct = new CancellationToken(cancelled);

        // Act
        var error = operation switch
        {
            nameof(ITenantCacheBackend.TryGetAsync) => (await backend.TryGetAsync(Key, ct)).Error,
            nameof(ITenantCacheBackend.SetAsync) => await backend.SetAsync(Key, [], Expiration, ct),
            _ => await backend.RemoveAsync(Key, ct),
        };

        // Assert
        Assert.Equal((operation, cancelled, (int?)expectedCode, "msghatch:tenants:v1"), (operation, cancelled, error?.Type.Code, (string?)cache.ReceivedCalls().Single().GetArguments()[0]));
    }

    [Fact]
    public async Task TryGetAsync_ListOfAnotherInstanceOnADistributedCache_ReadsItWhole_D413()
    {
        // Arrange
        var shared = new SharedDistributedCache();
        await using var first = AHostOn(shared);
        await using var second = AHostOn(shared);
        await new HybridCacheTenantBackend(first.GetRequiredService<HybridCache>()).SetAsync(Key, TwoTenants, Expiration, Ct);

        // Act
        var cached = await new HybridCacheTenantBackend(second.GetRequiredService<HybridCache>()).TryGetAsync(Key, Ct);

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

    private static HybridCache AHybridCacheThatThrows(Exception exception)
    {
        var cache = Substitute.For<HybridCache>();
        cache.GetOrCreateAsync<Func<CancellationToken, ValueTask<HybridCacheTenantEntry?>>, HybridCacheTenantEntry?>(
            default!, default!, default!, default, default, default).ThrowsAsyncForAnyArgs(exception);
        cache.SetAsync<HybridCacheTenantEntry>(default!, default!, default, default, default).ThrowsAsyncForAnyArgs(exception);
        cache.RemoveAsync(default(string)!, default).ThrowsAsyncForAnyArgs(exception);
        return cache;
    }
}
