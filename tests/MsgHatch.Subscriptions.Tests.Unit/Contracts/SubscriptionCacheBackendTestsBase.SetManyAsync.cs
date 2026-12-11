using MsgHatch.Channels.Email;
using MsgHatch.Domain.Identity;
using MsgHatch.Subscriptions.Caching;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;

namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

public abstract partial class SubscriptionCacheBackendTestsBase<TBackend>
{
    [Fact]
    public async Task SetManyAsync_TwoSubscriptions_TryGetManyAsyncReadsThemBackWhole()
    {
        // Arrange
        const string key = "msghatch:sub:t:t1:A:u:1";
        await SetAsync(key, TwoSubscriptions, [TenantTag]);
        var found = new IReadOnlyList<Subscription>?[1];

        // Act
        var failure = await Backend.TryGetManyAsync(new[] { key }, found, Ct);

        // Assert
        Assert.Null(failure);
        Assert.Equal(TwoSubscriptions, found[0]);
    }

    [Fact]
    public async Task SetManyAsync_EmptyList_TryGetManyAsyncGivesAnEmptyListNotNull()
    {
        // Arrange
        const string key = "msghatch:sub:t:t1:A:u:2";
        await SetAsync(key, [], [TenantTag]);

        // Act
        var subscriptions = await ReadAsync(key);

        // Assert
        Assert.Equal(0, subscriptions?.Count);
    }

    [Fact]
    public async Task SetManyAsync_ThreeEntries_EachOneReadsBack()
    {
        // Arrange
        IReadOnlyList<Subscription> ofCompany =
            [TestSubscriptions.A(owner: SubscriptionOwner.ForCompany(new CompanyId("100")), channel: EmailChannel.Id, settings: new EmailChannelSettings())];
        string[] keys = ["msghatch:sub:t:t1:A:d", "msghatch:sub:t:t1:A:c:100", "msghatch:sub:t:t1:A:u:1"];
        SubscriptionCacheEntry[] entries =
        [
            new(keys[0], [], [TenantTag, "msghatch:sub:t:t1:d"]),
            new(keys[1], ofCompany, [TenantTag, "msghatch:sub:t:t1:c:100"]),
            new(keys[2], TwoSubscriptions, [TenantTag, "msghatch:sub:t:t1:u:1"]),
        ];

        // Act
        var failure = await Backend.SetManyAsync(entries, Expiration, Ct);

        // Assert
        Assert.Null(failure);
        var found = new IReadOnlyList<Subscription>?[keys.Length];
        await Backend.TryGetManyAsync(keys, found, Ct);
        IReadOnlyList<Subscription>?[] expected = [[], ofCompany, TwoSubscriptions];
        Assert.Equal(expected, found);
    }

    [Theory]
    [MemberData(nameof(SubscriptionCacheBackendTestRows.ExpirationRows), MemberType = typeof(SubscriptionCacheBackendTestRows))]
    public async Task SetManyAsync_ExpirationOfOneMinute_KeepsTheEntryUntilItEnds(int secondsLater, bool expectedCached)
    {
        // Arrange
        const string key = "msghatch:sub:t:t1:A:u:5";
        await Backend.SetManyAsync([new SubscriptionCacheEntry(key, TwoSubscriptions, [TenantTag])], TimeSpan.FromMinutes(1), Ct);
        TestData.Advance(TimeSpan.FromSeconds(secondsLater));

        // Act
        var cached = await IsCachedAsync(key);

        // Assert
        Assert.Equal((secondsLater, expectedCached), (secondsLater, cached));
    }

    [Fact]
    public async Task SetManyAsync_NewEntry_GivesNoError()
    {
        // Act
        var error = await SetAsync("msghatch:sub:t:t1:A:d", TwoSubscriptions, [TenantTag]);

        // Assert
        Assert.Null(error);
    }
}
