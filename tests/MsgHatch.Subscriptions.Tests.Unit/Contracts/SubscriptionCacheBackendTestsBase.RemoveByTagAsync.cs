using MsgHatch.Subscriptions.Caching;

namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

public abstract partial class SubscriptionCacheBackendTestsBase<TBackend>
{
    private const string _userKey1 = "msghatch:sub:t:t1:A:u:1";
    private const string _userKey2 = "msghatch:sub:t:t1:A:u:2";
    private const string _otherTenantKey = "msghatch:sub:t:t2:A:u:1";

    [Theory]
    [MemberData(nameof(SubscriptionCacheBackendTestRows.RemovedTagRows), MemberType = typeof(SubscriptionCacheBackendTestRows))]
    public async Task RemoveByTagAsync_Tag_RemovesTheEntriesOfThatTagAndKeepsTheOthers(string tag, bool[] expectedCached)
    {
        // Arrange
        await SetAsync(_userKey1, TwoSubscriptions, [TenantTag, "msghatch:sub:t:t1:u:1"]);
        await SetAsync(_userKey2, TwoSubscriptions, [TenantTag, "msghatch:sub:t:t1:u:2"]);
        await SetAsync(_otherTenantKey, TwoSubscriptions, ["msghatch:sub:t:t2", "msghatch:sub:t:t2:u:1"]);

        // Act
        var error = await Backend.RemoveByTagAsync(tag, Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal(expectedCached, new[] { await IsCachedAsync(_userKey1), await IsCachedAsync(_userKey2), await IsCachedAsync(_otherTenantKey) });
    }

    [Fact]
    public async Task RemoveByTagAsync_TagOfTwoEntriesOfSetMany_RemovesBoth()
    {
        // Arrange
        const string tag = "msghatch:sub:t:t1:c:100";
        string[] keys = ["msghatch:sub:t:t1:A:c:100", "msghatch:sub:t:t1:B:c:100", "msghatch:sub:t:t1:A:c:200"];
        await Backend.SetManyAsync(
            [
                new SubscriptionCacheEntry(keys[0], TwoSubscriptions, [TenantTag, tag]),
                new SubscriptionCacheEntry(keys[1], TwoSubscriptions, [TenantTag, tag]),
                new SubscriptionCacheEntry(keys[2], TwoSubscriptions, [TenantTag, "msghatch:sub:t:t1:c:200"]),
            ],
            Expiration, Ct);

        // Act
        var error = await Backend.RemoveByTagAsync(tag, Ct);

        // Assert
        bool[] cached = [await IsCachedAsync(keys[0]), await IsCachedAsync(keys[1]), await IsCachedAsync(keys[2])];
        Assert.Null(error);
        Assert.Equal([false, false, true], cached);
    }
}
