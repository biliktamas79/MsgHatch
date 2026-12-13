using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Channels.Email;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Caching.Hybrid.DependencyInjection;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using MsgHatch.Subscriptions.Caching.Hybrid.Tests.Unit.TestTypes;
using MsgHatch.Subscriptions.Tests.Unit.Contracts;

namespace MsgHatch.Subscriptions.Caching.Hybrid.Tests.Unit;

public sealed class HybridCacheSubscriptionBackendUnitTests : SubscriptionCacheBackendTestsBase<ISubscriptionCacheBackend>
{
    private const string _key = "msghatch:sub:n:A:d";
    private const string _keyOfTheFormat = "msghatch:sub:n:A:d:v1";
    private const string _tag = "msghatch:sub:n";
    private static readonly string[] _tags = [_tag];

    public HybridCacheSubscriptionBackendUnitTests()
        : this(new HybridCacheSubscriptionBackendTestData())
    {
    }

    private HybridCacheSubscriptionBackendUnitTests(HybridCacheSubscriptionBackendTestData testData)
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
    public async Task Operation_ExceptionOfHybridCache_GivesTheErrorOfItsKind(string operation, bool cancelled, int expectedCode, int expectedCalls)
    {
        // Arrange
        var cache = new FakeHybridCache(cancelled ? new OperationCanceledException() : new InvalidOperationException());
        await using var services = HostWith(cache);
        var backend = services.GetRequiredService<ISubscriptionCacheBackend>();
        var ct = new CancellationToken(cancelled);

        // Act
        var error = await CallAsync(backend, operation, ct);

        // Assert
        Assert.Equal((operation, cancelled, (int?)expectedCode), (operation, cancelled, error?.Type.Code));
        AssertCalls(cache, operation, expectedCalls, ct);
    }

    [Fact]
    public async Task TryGetManyAsync_OperationCanceledExceptionWithNoCancelledToken_GivesUnavailable()
    {
        // Arrange
        var cache = new FakeHybridCache(new OperationCanceledException());
        await using var services = HostWith(cache);
        var backend = services.GetRequiredService<ISubscriptionCacheBackend>();

        // Act
        var error = await CallAsync(backend, nameof(ISubscriptionCacheBackend.TryGetManyAsync), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
        AssertCalls(cache, nameof(ISubscriptionCacheBackend.TryGetManyAsync), 1, Ct);
    }

    [Fact]
    public async Task TryGetManyAsync_OneFailedReadInTheFirstBatch_StartsNoSecondBatchAndGivesTheFailure()
    {
        // Arrange
        var cache = new FakeHybridCache(new InvalidOperationException(), onlyFailingCall: 6);
        await using var services = HostWith(cache);
        var backend = services.GetRequiredService<ISubscriptionCacheBackend>();
        string[] keys = [.. Enumerable.Range(0, 100).Select(static index => $"msghatch:sub:n:A:u:{index}")];

        // Act
        var error = await backend.TryGetManyAsync(keys, new IReadOnlyList<Subscription>?[keys.Length], Ct);

        // Assert
        Assert.Equal((503, 16), (error?.Type.Code, cache.Calls.Count));
    }

    [Fact]
    public async Task SetManyAsync_OneFailedSetInTheFirstBatch_StartsNoSecondBatchAndGivesTheFailure()
    {
        // Arrange
        var cache = new FakeHybridCache(new InvalidOperationException(), onlyFailingCall: 6);
        await using var services = HostWith(cache);
        var backend = services.GetRequiredService<ISubscriptionCacheBackend>();
        SubscriptionCacheEntry[] entries = [.. Enumerable.Range(0, 100).Select(static index => new SubscriptionCacheEntry($"msghatch:sub:n:A:u:{index}", [], _tags))];

        // Act
        var error = await backend.SetManyAsync(entries, TimeSpan.FromMinutes(1), Ct);

        // Assert
        Assert.Equal((503, 16), (error?.Type.Code, cache.Calls.Count));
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
        await writerServices.GetRequiredService<HybridCache>().SetAsync(_key, "an entry of an old format", cancellationToken: Ct);
        var reader = readerServices.GetRequiredService<ISubscriptionCacheBackend>();

        // Act
        var read = await ReadAsync(reader, _key);

        // Assert
        Assert.Equal((false, (IReadOnlyList<Subscription>?)null), (read.IsFailure, read.Value));
    }

    private static async Task<(bool IsFailure, IReadOnlyList<Subscription>? Value)> ReadAsync(ISubscriptionCacheBackend backend, string key)
    {
        var found = new IReadOnlyList<Subscription>?[1];
        var failure = await backend.TryGetManyAsync(new[] { key }, found, Ct);
        return (failure is not null, found[0]);
    }

    private static ServiceProvider HostOn(IDistributedCache distributed)
    {
        var services = TestHost.CreateServices();
        services.AddSingleton(distributed);
        services.AddMsgHatch().AddScenarioMessages().UseHybridSubscriptionCache();
        return services.Build();
    }

    private static ServiceProvider HostWith(HybridCache cache)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch().AddScenarioMessages().UseHybridSubscriptionCache();
        services.AddSingleton(cache);
        return services.Build();
    }

    private static async Task<Failure?> CallAsync(ISubscriptionCacheBackend backend, string operation, CancellationToken ct) => operation switch
    {
        nameof(ISubscriptionCacheBackend.TryGetManyAsync) => await backend.TryGetManyAsync(new[] { _key }, new IReadOnlyList<Subscription>?[1], ct),
        nameof(ISubscriptionCacheBackend.SetManyAsync) => await backend.SetManyAsync([new SubscriptionCacheEntry(_key, [], _tags)], TimeSpan.FromMinutes(1), ct),
        _ => await backend.RemoveByTagAsync(_tag, ct),
    };

    private static void AssertCalls(FakeHybridCache cache, string operation, int count, CancellationToken ct)
    {
        var (method, key) = operation switch
        {
            nameof(ISubscriptionCacheBackend.TryGetManyAsync) => (nameof(HybridCache.GetOrCreateAsync), _keyOfTheFormat),
            nameof(ISubscriptionCacheBackend.SetManyAsync) => (nameof(HybridCache.SetAsync), _keyOfTheFormat),
            _ => (nameof(HybridCache.RemoveByTagAsync), _tag),
        };
        var calls = cache.Calls.Where(call => call.Operation == method).ToArray();
        Assert.Equal(count, calls.Length);
        foreach (var call in calls)
        {
            Assert.Equal((key, ct), (call.Key, call.Token));
            AssertOptionsAndTags(operation, call);
        }
    }

    private static void AssertOptionsAndTags(string operation, FakeHybridCacheCall call)
    {
        switch (operation)
        {
            case nameof(ISubscriptionCacheBackend.TryGetManyAsync):
                Assert.Equal((HybridCacheEntryFlags.DisableLocalCacheWrite | HybridCacheEntryFlags.DisableDistributedCacheWrite, true), (call.Options!.Flags, call.Tags is null));
                break;
            case nameof(ISubscriptionCacheBackend.SetManyAsync):
                Assert.Equal(TimeSpan.FromMinutes(1), call.Options!.Expiration);
                Assert.Equal(_tags, call.Tags);
                break;
        }
    }
}
