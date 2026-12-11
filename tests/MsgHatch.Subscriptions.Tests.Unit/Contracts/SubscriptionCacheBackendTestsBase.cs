using MsgHatch.Channels.Email;
using MsgHatch.Channels.SignalR;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Caching;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

/// <summary>
/// The use cases of <see cref="ISubscriptionCacheBackend"/> (section 5.5). Each backend gets them with one subclass that
/// only builds the backend on a new real in-memory cache, and its test data abstraction. The settings of the subscriptions
/// are of the channels of <see cref="ScenarioContentTypes"/>, so a backend can write them (D387).
/// </summary>
/// <typeparam name="TBackend">The backend type.</typeparam>
public abstract partial class SubscriptionCacheBackendTestsBase<TBackend> : IAsyncDisposable
    where TBackend : class, ISubscriptionCacheBackend
{
    protected const string TenantTag = "msghatch:sub:t:t1";

    protected static readonly TimeSpan Expiration = TimeSpan.FromMinutes(1);
    protected static readonly IReadOnlyList<Subscription> TwoSubscriptions =
    [
        TestSubscriptions.A(
            owner: SubscriptionOwner.ForUser(new UserId("1")), channel: EmailChannel.Id, settings: new EmailChannelSettings("en", To: [new EmailAddress("ops@example.com")])),
        TestSubscriptions.A(
            owner: SubscriptionOwner.ForUser(new UserId("1")), channel: SignalRChannel.Id, settings: new SignalRChannelSettings(),
            recipients: SubscriptionRecipients.ForUsers([new UserId("2"), new UserId("3")])),
    ];

    protected SubscriptionCacheBackendTestsBase(TBackend backend, ISubscriptionCacheBackendTestData testData)
    {
        ArgumentNullException.ThrowIfNull(backend);
        ArgumentNullException.ThrowIfNull(testData);
        Backend = backend;
        TestData = testData;
    }

    protected TBackend Backend { get; }

    protected ISubscriptionCacheBackendTestData TestData { get; }

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return TestData.DisposeAsync();
    }

    protected async Task<bool> IsCachedAsync(string key) => await ReadAsync(key) is not null;

    /// <summary>Reads one key with <see cref="ISubscriptionCacheBackend.TryGetManyAsync"/>.</summary>
    protected async Task<IReadOnlyList<Subscription>?> ReadAsync(string key)
    {
        var found = new IReadOnlyList<Subscription>?[1];
        await Backend.TryGetManyAsync(new[] { key }, found, Ct);
        return found[0];
    }

    /// <summary>Keeps one entry with <see cref="ISubscriptionCacheBackend.SetManyAsync"/>.</summary>
    protected async Task<Failure?> SetAsync(string key, IReadOnlyList<Subscription> subscriptions, IReadOnlyList<string> tags) =>
        await Backend.SetManyAsync([new SubscriptionCacheEntry(key, subscriptions, tags)], Expiration, Ct);
}
