using MsgHatch.Domain.Failures;

namespace MsgHatch.Subscriptions.Caching;

/// <summary>
/// The cache of the subscription caching wrapper (D39). The packages <c>MsgHatch.Subscriptions.Caching.Hybrid</c> and
/// <c>MsgHatch.Subscriptions.Caching.FusionCache</c> implement it. It is a thread-safe singleton for all tenants, because
/// each key and tag holds its tenant (D114). Each method returns an error for a failure and does not throw. A read and a
/// set take many keys in one call (D553), so a backend on a distributed cache can read them at the same time.
/// </summary>
public interface ISubscriptionCacheBackend
{
    /// <summary>
    /// Writes the subscriptions of each key into <paramref name="found"/> at the position of the key, or null for a miss.
    /// A miss stores nothing. A failure counts each key as a miss, so the caller reads no position after a failure. The
    /// backend uses <paramref name="keys"/> and <paramref name="found"/> only until its task ends, so it awaits each read
    /// that it started, also after a failure or a cancel.
    /// </summary>
    /// <param name="keys">The keys.</param>
    /// <param name="found">The subscriptions of each key. It has the length of <paramref name="keys"/>.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, or an error.</returns>
    /// <exception cref="ArgumentException"><paramref name="found"/> does not have the length of <paramref name="keys"/>.</exception>
    ValueTask<Failure?> TryGetManyAsync(ReadOnlyMemory<string> keys, Memory<IReadOnlyList<Subscription>?> found, CancellationToken ct);

    /// <summary>Keeps the subscriptions of each entry, also an empty list, with the tags of the entry and an expiration.</summary>
    /// <param name="entries">The entries. The caller does not change a list after the call.</param>
    /// <param name="expiration">The time that the cache keeps each entry.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, or an error.</returns>
    ValueTask<Failure?> SetManyAsync(IReadOnlyList<SubscriptionCacheEntry> entries, TimeSpan expiration, CancellationToken ct);

    /// <summary>Removes each entry with the tag.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, or an error.</returns>
    ValueTask<Failure?> RemoveByTagAsync(string tag, CancellationToken ct);
}
