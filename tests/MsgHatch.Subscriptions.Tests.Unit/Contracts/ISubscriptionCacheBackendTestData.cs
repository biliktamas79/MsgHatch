using MsgHatch.Subscriptions.Caching;

namespace MsgHatch.Subscriptions.Tests.Unit.Contracts;

/// <summary>
/// What the cache backend interface cannot do: look for an entry in the cache itself, move the clock of the cache
/// forward, build a backend whose cache reads wait for a gate, and free the cache.
/// </summary>
public interface ISubscriptionCacheBackendTestData : IAsyncDisposable
{
    ValueTask<bool> ContainsAsync(string key, CancellationToken ct);

    void Advance(TimeSpan time);

    /// <summary>Builds a backend on a doubled cache, whose reads go through <paramref name="gate"/>.</summary>
    ISubscriptionCacheBackend WithGatedReads(CacheReadGate gate);
}
