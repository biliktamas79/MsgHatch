using System.Text;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Caching.FusionCache.DependencyInjection;
using MsgHatch.Subscriptions.Caching.FusionCache.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Tests.Unit.Contracts;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ZiggyCreatures.Caching.Fusion;

namespace MsgHatch.Subscriptions.Caching.FusionCache.Tests.Unit;

public sealed class FusionCacheSubscriptionBackendUnitTests : SubscriptionCacheBackendTestsBase<ISubscriptionCacheBackend>
{
    private const string _key = "msghatch:sub:n:A:d";
    private const string _keyOfTheFormat = "msghatch:sub:n:A:d:v1";
    private const string _tag = "msghatch:sub:n";
    private static readonly string[] _tags = [_tag];

    public FusionCacheSubscriptionBackendUnitTests()
        : this(new FusionCacheSubscriptionBackendTestData())
    {
    }

    private FusionCacheSubscriptionBackendUnitTests(FusionCacheSubscriptionBackendTestData testData)
        : base(testData.Backend, testData)
    {
    }

    public static TheoryData<string, bool, int, int> ExceptionRows => new()
    {
        { nameof(ISubscriptionCacheBackend.TryGetManyAsync), false, 503, 1 },
        { nameof(ISubscriptionCacheBackend.SetManyAsync), false, 503, 1 },
        { nameof(ISubscriptionCacheBackend.RemoveByTagAsync), false, 503, 1 },
        { nameof(ISubscriptionCacheBackend.TryGetManyAsync), true, 460, 0 },
        { nameof(ISubscriptionCacheBackend.SetManyAsync), true, 460, 0 },
        { nameof(ISubscriptionCacheBackend.RemoveByTagAsync), true, 460, 1 },
    };

    [Theory]
    [MemberData(nameof(ExceptionRows))]
    public async Task Operation_ExceptionOfFusionCache_GivesTheErrorOfItsKind(string operation, bool cancelled, int expectedCode, int expectedCalls)
    {
        // Arrange
        var cache = ACacheThatThrows(cancelled ? new OperationCanceledException() : new InvalidOperationException());
        await using var services = HostWith(AProviderOf(cache));
        var backend = services.GetRequiredService<ISubscriptionCacheBackend>();
        var ct = new CancellationToken(cancelled);

        // Act
        var error = await CallAsync(backend, operation, ct);

        // Assert
        Assert.Equal((operation, cancelled, (int?)expectedCode), (operation, cancelled, error?.Type.Code));
        await ReceivedCallsAsync(cache, operation, expectedCalls, ct);
    }

    [Fact]
    public async Task TryGetManyAsync_OperationCanceledExceptionWithNoCancelledToken_GivesUnavailable()
    {
        // Arrange
        var cache = ACacheThatThrows(new OperationCanceledException());
        await using var services = HostWith(AProviderOf(cache));
        var backend = services.GetRequiredService<ISubscriptionCacheBackend>();

        // Act
        var error = await CallAsync(backend, nameof(ISubscriptionCacheBackend.TryGetManyAsync), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
        await ReceivedCallsAsync(cache, nameof(ISubscriptionCacheBackend.TryGetManyAsync), 1, Ct);
    }

    [Fact]
    public async Task TryGetManyAsync_OneFailedReadInTheFirstBatch_StartsNoSecondBatchAndGivesTheFailure()
    {
        // Arrange
        var started = 0;
        var cache = ACacheThatFailsOnlyTheSixthCall(() => Interlocked.Increment(ref started));
        await using var services = HostWith(AProviderOf(cache));
        var backend = services.GetRequiredService<ISubscriptionCacheBackend>();
        string[] keys = [.. Enumerable.Range(0, 100).Select(static index => $"msghatch:sub:n:A:u:{index}")];

        // Act
        var error = await backend.TryGetManyAsync(keys, new IReadOnlyList<Subscription>?[keys.Length], Ct);

        // Assert
        Assert.Equal((503, 16), (error?.Type.Code, started));
    }

    [Fact]
    public async Task SetManyAsync_OneFailedSetInTheFirstBatch_StartsNoSecondBatchAndGivesTheFailure()
    {
        // Arrange
        var started = 0;
        var cache = ACacheThatFailsOnlyTheSixthCall(() => Interlocked.Increment(ref started));
        await using var services = HostWith(AProviderOf(cache));
        var backend = services.GetRequiredService<ISubscriptionCacheBackend>();
        SubscriptionCacheEntry[] entries = [.. Enumerable.Range(0, 100).Select(static index => new SubscriptionCacheEntry($"msghatch:sub:n:A:u:{index}", [], _tags))];

        // Act
        var error = await backend.SetManyAsync(entries, TimeSpan.FromMinutes(1), Ct);

        // Assert
        Assert.Equal((503, 16), (error?.Type.Code, started));
    }

    [Fact]
    public async Task SetManyAsync_DefaultEntryOptionsWithASizeOnAMemoryCacheWithALimit_KeepsTheList_C11()
    {
        // Arrange
        using var memory = new MemoryCache(new MemoryCacheOptions { SizeLimit = 10 });
        await using var services = HostWith(fusionCache => fusionCache.WithMemoryCache(memory).WithDefaultEntryOptions(static options => options.Size = 1));
        var backend = services.GetRequiredService<ISubscriptionCacheBackend>();

        // Act
        var error = await backend.SetManyAsync([new SubscriptionCacheEntry(_key, TwoSubscriptions, _tags)], TimeSpan.FromMinutes(1), Ct);

        // Assert
        Assert.Equal(((Failure?)null, (int?)2), (error, (await ReadAsync(backend, _key)).Value?.Count));
    }

    [Fact]
    public async Task TryGetManyAsync_UserOptOutAndEmailSubscriptionOfAnotherInstanceOnADistributedCache_ReadsThemWhole_D387()
    {
        // Arrange
        var distributed = new SharedDistributedCache();
        await using var writerServices = HostOn(distributed);
        await using var readerServices = HostOn(distributed);
        var writer = writerServices.GetRequiredService<ISubscriptionCacheBackend>();
        var reader = readerServices.GetRequiredService<ISubscriptionCacheBackend>();
        var user = SubscriptionOwner.ForUser(new UserId("1"));
        IReadOnlyList<Subscription> subscriptions =
        [
            TestSubscriptions.A(owner: user, kind: SubscriptionKind.OptOut),
            TestSubscriptions.A(owner: user, channel: EmailChannel.Id, settings: new EmailChannelSettings("en", To: [new EmailAddress("ops@example.com")])),
        ];
        await writer.SetManyAsync([new SubscriptionCacheEntry(_key, subscriptions, _tags)], TimeSpan.FromMinutes(1), Ct);

        // Act
        var read = await ReadAsync(reader, _key);

        // Assert
        Assert.Equal(subscriptions, read.Value);
    }

    [Fact]
    public async Task TryGetManyAsync_EntryOfAnotherInstanceUnderTheKeyWithNoFormatVersion_GivesAMiss_D387()
    {
        // Arrange
        var distributed = new SharedDistributedCache();
        await using var writerServices = HostOn(distributed);
        await using var readerServices = HostOn(distributed);
        var writerCache = writerServices.GetRequiredService<IFusionCacheProvider>().GetCache(FusionCacheSubscriptionBackendTestData.CacheName);
        await writerCache.SetAsync(_key, "[]"u8.ToArray(), token: Ct);
        var reader = readerServices.GetRequiredService<ISubscriptionCacheBackend>();

        // Act
        var read = await ReadAsync(reader, _key);

        // Assert
        Assert.Equal((false, (IReadOnlyList<Subscription>?)null), (read.IsFailure, read.Value));
    }

    [Fact]
    public async Task TryGetManyAsync_SecondReadOfAnEntryInMemory_GivesTheListOfTheFirstRead_D152()
    {
        // Arrange
        await Backend.SetManyAsync([new SubscriptionCacheEntry(_key, TwoSubscriptions, _tags)], TimeSpan.FromMinutes(1), Ct);
        var first = await ReadAsync(Backend, _key);

        // Act
        var second = await ReadAsync(Backend, _key);

        // Assert
        Assert.Same(first.Value, second.Value);
    }

    private static async Task<(bool IsFailure, IReadOnlyList<Subscription>? Value)> ReadAsync(ISubscriptionCacheBackend backend, string key)
    {
        var found = new IReadOnlyList<Subscription>?[1];
        var failure = await backend.TryGetManyAsync(new[] { key }, found, Ct);
        return (failure is not null, found[0]);
    }

    private static ServiceProvider HostOn(IDistributedCache distributed) =>
        HostWith(fusionCache => fusionCache.WithSerializer(new ReflectionJsonSerializer()).WithDistributedCache(distributed));

    private static ServiceProvider HostWith(Action<IFusionCacheBuilder> configureFusionCache)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddScenarioMessages().UseFusionSubscriptionCache(configureFusionCache: configureFusionCache);
        return services.Build();
    }

    private static ServiceProvider HostWith(IFusionCacheProvider caches)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddScenarioMessages().UseFusionSubscriptionCache();
        services.AddSingleton(caches);
        return services.Build();
    }

    private static IFusionCache ACacheThatThrows(Exception exception)
    {
        var cache = Substitute.For<IFusionCache>();
        cache.CreateEntryOptions(default, default).ReturnsForAnyArgs(static call => new FusionCacheEntryOptions(call.ArgAt<TimeSpan?>(1)));
        cache.TryGetAsync<byte[]>(default!, default, default).ThrowsAsyncForAnyArgs(exception);
        cache.SetAsync<byte[]>(default!, default!, default(FusionCacheEntryOptions), default, default).ThrowsAsyncForAnyArgs(exception);
        cache.RemoveByTagAsync(default(string)!, default, default).ThrowsAsyncForAnyArgs(exception);
        return cache;
    }

    private static IFusionCache ACacheThatFailsOnlyTheSixthCall(Func<int> countCall)
    {
        var cache = Substitute.For<IFusionCache>();
        cache.CreateEntryOptions(default, default).ReturnsForAnyArgs(static call => new FusionCacheEntryOptions(call.ArgAt<TimeSpan?>(1)));
        cache.TryGetAsync<byte[]>(default!, default, default).ReturnsForAnyArgs(_ => countCall() == 6
            ? ValueTask.FromException<MaybeValue<byte[]>>(new InvalidOperationException())
            : ValueTask.FromResult(default(MaybeValue<byte[]>)));
        cache.SetAsync<byte[]>(default!, default!, default(FusionCacheEntryOptions), default, default).ReturnsForAnyArgs(_ => countCall() == 6
            ? ValueTask.FromException(new InvalidOperationException())
            : ValueTask.CompletedTask);
        return cache;
    }

    private static IFusionCacheProvider AProviderOf(IFusionCache cache)
    {
        var caches = Substitute.For<IFusionCacheProvider>();
        caches.GetCache(FusionCacheSubscriptionBackendTestData.CacheName).Returns(cache);
        return caches;
    }

    private static async Task<Failure?> CallAsync(ISubscriptionCacheBackend backend, string operation, CancellationToken ct) => operation switch
    {
        nameof(ISubscriptionCacheBackend.TryGetManyAsync) => await backend.TryGetManyAsync(new[] { _key }, new IReadOnlyList<Subscription>?[1], ct),
        nameof(ISubscriptionCacheBackend.SetManyAsync) => await backend.SetManyAsync([new SubscriptionCacheEntry(_key, [], _tags)], TimeSpan.FromMinutes(1), ct),
        _ => await backend.RemoveByTagAsync(_tag, ct),
    };

    private static async Task ReceivedCallsAsync(IFusionCache cache, string operation, int count, CancellationToken ct)
    {
        switch (operation)
        {
            case nameof(ISubscriptionCacheBackend.TryGetManyAsync):
                await cache.Received(count).TryGetAsync<byte[]>(_keyOfTheFormat, null, ct);
                break;
            case nameof(ISubscriptionCacheBackend.SetManyAsync):
                await cache.Received(count).SetAsync(
                    _keyOfTheFormat,
                    Arg.Is<byte[]>(json => Encoding.UTF8.GetString(json) == "[]"),
                    Arg.Is<FusionCacheEntryOptions>(options =>
                        options.Duration == TimeSpan.FromMinutes(1) && !options.SkipDistributedCacheWrite && !options.SkipBackplaneNotifications),
                    _tags,
                    ct);
                break;
            default:
                await cache.Received(count).RemoveByTagAsync(_tag, null, ct);
                break;
        }
    }
}
