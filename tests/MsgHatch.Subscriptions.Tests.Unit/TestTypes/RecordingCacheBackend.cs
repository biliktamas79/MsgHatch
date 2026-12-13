using System.Collections.Concurrent;
using MsgHatch.Domain.Failures;
using MsgHatch.Subscriptions.Caching;

namespace MsgHatch.Subscriptions.Tests.Unit.TestTypes;

/// <summary>
/// A cache backend in memory for the tests of the caching wrapper. It records each call with a copy of its keys, its
/// entries, or its tag while the call runs, because the caching wrapper gives its pooled arrays back after the call. It
/// gives each kept list back with no copy, and it can fail one operation. A failed read still writes its hits, so a test
/// shows that the caller counts each key as a miss.
/// </summary>
/// <param name="failingOperation">The operation that gives <paramref name="failureType"/>, or null.</param>
/// <param name="failureType">The type of the failure, <see cref="FailureTypes.Unavailable"/> when null.</param>
public sealed class RecordingCacheBackend(string? failingOperation = null, FailureType? failureType = null) : ISubscriptionCacheBackend
{
    private readonly ConcurrentDictionary<string, (IReadOnlyList<Subscription> Subscriptions, IReadOnlyList<string> Tags)> _entries =
        new(StringComparer.Ordinal);

    private readonly ConcurrentQueue<(string Operation, string[] Keys)> _calls = new();
    private readonly ConcurrentQueue<(SubscriptionCacheEntry Entry, TimeSpan Expiration)> _sets = new();
    private readonly ConcurrentQueue<CancellationToken> _removeTokens = new();

    /// <summary>Each call in its order: the operation, and the keys of a read or a set, or the tag of a remove.</summary>
    public IReadOnlyList<(string Operation, string[] Keys)> Calls => [.. _calls];

    /// <summary>Each entry of each set, with the expiration of its call.</summary>
    public IReadOnlyList<(SubscriptionCacheEntry Entry, TimeSpan Expiration)> Sets => [.. _sets];

    /// <summary>The token of each remove by tag, in the order of the calls.</summary>
    public IReadOnlyList<CancellationToken> RemoveTokens => [.. _removeTokens];

    /// <summary>Each call as one text, for example <c>TryGetManyAsync k1 k2, RemoveByTagAsync t</c>.</summary>
    public string CallText => string.Join(", ", _calls.Select(static call => $"{call.Operation} {string.Join(' ', call.Keys)}"));

    /// <summary>Keeps an entry with no tag before the test.</summary>
    public RecordingCacheBackend With(string key, params Subscription[] subscriptions)
    {
        _entries[key] = (subscriptions, []);
        return this;
    }

    public ValueTask<Failure?> TryGetManyAsync(ReadOnlyMemory<string> keys, Memory<IReadOnlyList<Subscription>?> found, CancellationToken ct)
    {
        _calls.Enqueue((nameof(TryGetManyAsync), keys.ToArray()));
        for (var index = 0; index < keys.Length; index++)
        {
            found.Span[index] = _entries.TryGetValue(keys.Span[index], out var entry) ? entry.Subscriptions : null;
        }

        return ValueTask.FromResult(FailureOf(nameof(TryGetManyAsync)));
    }

    public ValueTask<Failure?> SetManyAsync(IReadOnlyList<SubscriptionCacheEntry> entries, TimeSpan expiration, CancellationToken ct)
    {
        _calls.Enqueue((nameof(SetManyAsync), [.. entries.Select(static entry => entry.Key)]));
        foreach (var entry in entries)
        {
            _sets.Enqueue((entry, expiration));
        }

        var failure = FailureOf(nameof(SetManyAsync));
        if (failure is null)
        {
            foreach (var entry in entries)
            {
                _entries[entry.Key] = (entry.Subscriptions, entry.Tags);
            }
        }

        return ValueTask.FromResult(failure);
    }

    public ValueTask<Failure?> RemoveByTagAsync(string tag, CancellationToken ct)
    {
        _calls.Enqueue((nameof(RemoveByTagAsync), [tag]));
        _removeTokens.Enqueue(ct);
        var failure = FailureOf(nameof(RemoveByTagAsync));
        if (failure is null)
        {
            foreach (var key in _entries.Where(entry => entry.Value.Tags.Contains(tag)).Select(static entry => entry.Key))
            {
                _entries.TryRemove(key, out _);
            }
        }

        return ValueTask.FromResult(failure);
    }

    private Failure? FailureOf(string operation) => operation == failingOperation ? new Failure(failureType ?? FailureTypes.Unavailable) : null;
}
