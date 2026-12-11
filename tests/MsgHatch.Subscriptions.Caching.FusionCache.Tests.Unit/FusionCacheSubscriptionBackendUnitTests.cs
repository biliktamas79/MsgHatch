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

public sealed class FusionCacheSubscriptionBackendUnitTests : SubscriptionCacheBackendTestsBase<FusionCacheSubscriptionBackend>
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
        : base(new FusionCacheSubscriptionBackend(testData.Caches, ScenarioContentTypes.SettingsJson), testData)
    {
    }

    public static TheoryData<string, bool, int> ExceptionRows => new()
    {
        { nameof(ISubscriptionCacheBackend.TryGetAsync), false, 503 },
        { nameof(ISubscriptionCacheBackend.SetAsync), false, 503 },
        { nameof(ISubscriptionCacheBackend.RemoveByTagAsync), false, 503 },
        { nameof(ISubscriptionCacheBackend.TryGetAsync), true, 460 },
        { nameof(ISubscriptionCacheBackend.SetAsync), true, 460 },
        { nameof(ISubscriptionCacheBackend.RemoveByTagAsync), true, 460 },
    };

    [Theory]
    [MemberData(nameof(ExceptionRows))]
    public async Task Operation_ExceptionOfFusionCache_GivesTheErrorOfItsKind(string operation, bool cancelled, int expectedCode)
    {
        // Arrange
        var cache = ACacheThatThrows(cancelled ? new OperationCanceledException() : new InvalidOperationException());
        var backend = new FusionCacheSubscriptionBackend(AProviderOf(cache), ScenarioContentTypes.SettingsJson);
        var ct = new CancellationToken(cancelled);

        // Act
        var error = await CallAsync(backend, operation, ct);

        // Assert
        Assert.Equal((operation, cancelled, (int?)expectedCode), (operation, cancelled, error?.Type.Code));
        await ReceivedOneCallAsync(cache, operation, ct);
    }

    [Fact]
    public async Task TryGetAsync_OperationCanceledExceptionWithNoCancelledToken_GivesUnavailable()
    {
        // Arrange
        var cache = ACacheThatThrows(new OperationCanceledException());
        var backend = new FusionCacheSubscriptionBackend(AProviderOf(cache), ScenarioContentTypes.SettingsJson);

        // Act
        var error = await CallAsync(backend, nameof(ISubscriptionCacheBackend.TryGetAsync), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
        await ReceivedOneCallAsync(cache, nameof(ISubscriptionCacheBackend.TryGetAsync), Ct);
    }

    [Fact]
    public async Task SetAsync_DefaultEntryOptionsWithASizeOnAMemoryCacheWithALimit_KeepsTheList_C11()
    {
        // Arrange
        using var memory = new MemoryCache(new MemoryCacheOptions { SizeLimit = 10 });
        await using var services = HostWith(fusionCache => fusionCache.WithMemoryCache(memory).WithDefaultEntryOptions(static options => options.Size = 1));
        var backend = services.GetRequiredService<ISubscriptionCacheBackend>();

        // Act
        var error = await backend.SetAsync(_key, TwoSubscriptions, _tags, TimeSpan.FromMinutes(1), Ct);

        // Assert
        Assert.Equal(((Failure?)null, (int?)2), (error, (await backend.TryGetAsync(_key, Ct)).Value?.Count));
    }

    [Fact]
    public async Task TryGetAsync_UserOptOutAndEmailSubscriptionOfAnotherInstanceOnADistributedCache_ReadsThemWhole_D387()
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
        await writer.SetAsync(_key, subscriptions, _tags, TimeSpan.FromMinutes(1), Ct);

        // Act
        var read = await reader.TryGetAsync(_key, Ct);

        // Assert
        Assert.Equal(subscriptions, read.Value);
    }

    [Fact]
    public async Task TryGetAsync_EntryOfAnotherInstanceUnderTheKeyWithNoFormatVersion_GivesAMiss_D387()
    {
        // Arrange
        var distributed = new SharedDistributedCache();
        await using var writerServices = HostOn(distributed);
        await using var readerServices = HostOn(distributed);
        var writerCache = writerServices.GetRequiredService<IFusionCacheProvider>().GetCache(FusionCacheSubscriptionBackend.CacheName);
        await writerCache.SetAsync(_key, "[]"u8.ToArray(), token: Ct);
        var reader = readerServices.GetRequiredService<ISubscriptionCacheBackend>();

        // Act
        var read = await reader.TryGetAsync(_key, Ct);

        // Assert
        Assert.Equal((false, (IReadOnlyList<Subscription>?)null), (read.IsFailure, read.Value));
    }

    [Fact]
    public async Task TryGetAsync_SecondReadOfAnEntryInMemory_GivesTheListOfTheFirstRead_D152()
    {
        // Arrange
        await Backend.SetAsync(_key, TwoSubscriptions, _tags, TimeSpan.FromMinutes(1), Ct);
        var first = await Backend.TryGetAsync(_key, Ct);

        // Act
        var second = await Backend.TryGetAsync(_key, Ct);

        // Assert
        Assert.Same(first.Value, second.Value);
    }

    private static ServiceProvider HostOn(IDistributedCache distributed) =>
        HostWith(fusionCache => fusionCache.WithSerializer(new ReflectionJsonSerializer()).WithDistributedCache(distributed));

    private static ServiceProvider HostWith(Action<IFusionCacheBuilder> configureFusionCache)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddScenarioMessages().UseFusionSubscriptionCache(configureFusionCache: configureFusionCache);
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

    private static IFusionCacheProvider AProviderOf(IFusionCache cache)
    {
        var caches = Substitute.For<IFusionCacheProvider>();
        caches.GetCache(FusionCacheSubscriptionBackend.CacheName).Returns(cache);
        return caches;
    }

    private static async Task<Failure?> CallAsync(FusionCacheSubscriptionBackend backend, string operation, CancellationToken ct) => operation switch
    {
        nameof(ISubscriptionCacheBackend.TryGetAsync) => (await backend.TryGetAsync(_key, ct)).Failure,
        nameof(ISubscriptionCacheBackend.SetAsync) => await backend.SetAsync(_key, [], _tags, TimeSpan.FromMinutes(1), ct),
        _ => await backend.RemoveByTagAsync(_tag, ct),
    };

    private static async Task ReceivedOneCallAsync(IFusionCache cache, string operation, CancellationToken ct)
    {
        switch (operation)
        {
            case nameof(ISubscriptionCacheBackend.TryGetAsync):
                await cache.Received(1).TryGetAsync<byte[]>(_keyOfTheFormat, null, ct);
                break;
            case nameof(ISubscriptionCacheBackend.SetAsync):
                await cache.Received(1).SetAsync(
                    _keyOfTheFormat,
                    Arg.Is<byte[]>(json => Encoding.UTF8.GetString(json) == "[]"),
                    Arg.Is<FusionCacheEntryOptions>(options =>
                        options.Duration == TimeSpan.FromMinutes(1) && !options.SkipDistributedCacheWrite && !options.SkipBackplaneNotifications),
                    _tags,
                    ct);
                break;
            default:
                await cache.Received(1).RemoveByTagAsync(_tag, null, ct);
                break;
        }
    }
}
