using System.Collections.Concurrent;
using MsgHatch.Domain.Failures;
using MsgHatch.Subscriptions.Caching;

namespace MsgHatch.Subscriptions.Tests.Performance;

/// <summary>
/// The cache backend of the benchmarks, on a dictionary in memory with no expiration. A hit gives the stored list with
/// no copy, so the backend allocates nothing on a hit.
/// </summary>
public sealed class PerfCacheBackend : ISubscriptionCacheBackend
{
    private readonly ConcurrentDictionary<string, IReadOnlyList<Subscription>> _entries = new(StringComparer.Ordinal);

    public ValueTask<Failure?> TryGetManyAsync(ReadOnlyMemory<string> keys, Memory<IReadOnlyList<Subscription>?> found, CancellationToken ct)
    {
        for (var index = 0; index < keys.Length; index++)
        {
            found.Span[index] = _entries.GetValueOrDefault(keys.Span[index]);
        }

        return ValueTask.FromResult<Failure?>(null);
    }

    public ValueTask<Failure?> SetManyAsync(IReadOnlyList<SubscriptionCacheEntry> entries, TimeSpan expiration, CancellationToken ct)
    {
        for (var index = 0; index < entries.Count; index++)
        {
            _entries[entries[index].Key] = entries[index].Subscriptions;
        }

        return ValueTask.FromResult<Failure?>(null);
    }

    public ValueTask<Failure?> RemoveByTagAsync(string tag, CancellationToken ct)
    {
        _entries.Clear();
        return ValueTask.FromResult<Failure?>(null);
    }
}
