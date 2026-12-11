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
    private readonly ConcurrentDictionary<string, ValueTask<FailureOr<IReadOnlyList<Subscription>?>>> _entries = new(StringComparer.Ordinal);

    public ValueTask<FailureOr<IReadOnlyList<Subscription>?>> TryGetAsync(string key, CancellationToken ct) =>
        _entries.TryGetValue(key, out var hit) ? hit : ValueTask.FromResult(FailureOr<IReadOnlyList<Subscription>?>.ForValue(null));

    public ValueTask<Failure?> SetAsync(
        string key, IReadOnlyList<Subscription> subscriptions, IReadOnlyList<string> tags, TimeSpan expiration, CancellationToken ct)
    {
        _entries[key] = ValueTask.FromResult(FailureOr<IReadOnlyList<Subscription>?>.ForValue(subscriptions));
        return ValueTask.FromResult<Failure?>(null);
    }

    public ValueTask<Failure?> RemoveByTagAsync(string tag, CancellationToken ct)
    {
        _entries.Clear();
        return ValueTask.FromResult<Failure?>(null);
    }
}
