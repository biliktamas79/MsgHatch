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
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MsgHatch.Subscriptions.Caching.Hybrid.Tests.Unit;

public sealed class HybridCacheSubscriptionBackendUnitTests : SubscriptionCacheBackendTestsBase<HybridCacheSubscriptionBackend>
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
        : base(new HybridCacheSubscriptionBackend(testData.Cache), testData)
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
        var cache = AHybridCacheThatThrows(cancelled ? new OperationCanceledException() : new InvalidOperationException());
        var backend = new HybridCacheSubscriptionBackend(cache);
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
        var cache = AHybridCacheThatThrows(new OperationCanceledException());
        var backend = new HybridCacheSubscriptionBackend(cache);

        // Act
        var error = await CallAsync(backend, nameof(ISubscriptionCacheBackend.TryGetManyAsync), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
        await ReceivedCallsAsync(cache, nameof(ISubscriptionCacheBackend.TryGetManyAsync), 1, Ct);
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
        await writerServices.GetRequiredService<HybridCache>().SetAsync(_key, new HybridCacheSubscriptionEntry([]), cancellationToken: Ct);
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

    private static HybridCache AHybridCacheThatThrows(Exception exception)
    {
        var cache = Substitute.For<HybridCache>();
        cache.GetOrCreateAsync<Func<CancellationToken, ValueTask<HybridCacheSubscriptionEntry?>>, HybridCacheSubscriptionEntry?>(
            default!, default!, default!, default, default, default).ThrowsAsyncForAnyArgs(exception);
        cache.SetAsync<HybridCacheSubscriptionEntry>(default!, default!, default, default, default).ThrowsAsyncForAnyArgs(exception);
        cache.RemoveByTagAsync(default(string)!, default).ThrowsAsyncForAnyArgs(exception);
        return cache;
    }

    private static async Task<Failure?> CallAsync(HybridCacheSubscriptionBackend backend, string operation, CancellationToken ct) => operation switch
    {
        nameof(ISubscriptionCacheBackend.TryGetManyAsync) => await backend.TryGetManyAsync(new[] { _key }, new IReadOnlyList<Subscription>?[1], ct),
        nameof(ISubscriptionCacheBackend.SetManyAsync) => await backend.SetManyAsync([new SubscriptionCacheEntry(_key, [], _tags)], TimeSpan.FromMinutes(1), ct),
        _ => await backend.RemoveByTagAsync(_tag, ct),
    };

    private static async Task ReceivedCallsAsync(HybridCache cache, string operation, int count, CancellationToken ct)
    {
        switch (operation)
        {
            case nameof(ISubscriptionCacheBackend.TryGetManyAsync):
                await cache.Received(count).GetOrCreateAsync(
                    _keyOfTheFormat,
                    Arg.Any<Func<CancellationToken, ValueTask<HybridCacheSubscriptionEntry?>>>(),
                    Arg.Any<Func<Func<CancellationToken, ValueTask<HybridCacheSubscriptionEntry?>>, CancellationToken, ValueTask<HybridCacheSubscriptionEntry?>>>(),
                    Arg.Is<HybridCacheEntryOptions?>(options =>
                        options!.Flags == (HybridCacheEntryFlags.DisableLocalCacheWrite | HybridCacheEntryFlags.DisableDistributedCacheWrite)),
                    null,
                    ct);
                break;
            case nameof(ISubscriptionCacheBackend.SetManyAsync):
                await cache.Received(count).SetAsync(
                    _keyOfTheFormat,
                    Arg.Is<HybridCacheSubscriptionEntry>(entry => entry.Subscriptions.Count == 0),
                    Arg.Is<HybridCacheEntryOptions?>(options => options!.Expiration == TimeSpan.FromMinutes(1)),
                    _tags,
                    ct);
                break;
            default:
                await cache.Received(count).RemoveByTagAsync(_tag, ct);
                break;
        }
    }
}
