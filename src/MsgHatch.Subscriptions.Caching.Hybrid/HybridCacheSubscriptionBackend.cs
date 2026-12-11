using Microsoft.Extensions.Caching.Hybrid;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Subscriptions.Caching.Hybrid;

/// <summary>
/// The subscription cache backend on <see cref="HybridCache"/> (section 4.15, D39). It keeps each list in a
/// <see cref="HybridCacheSubscriptionEntry"/> (D152), which a distributed level of HybridCache stores in the format of the
/// cached subscriptions (D387). The key of each entry ends with the version of that format. HybridCache reads and keeps
/// one key in one call, so a batch runs at most 16 calls at the same time (D553). Each exception of HybridCache becomes a
/// <see cref="Failure"/>. It is thread-safe.
/// </summary>
/// <param name="cache">The HybridCache of the host.</param>
internal sealed class HybridCacheSubscriptionBackend(HybridCache cache) : ISubscriptionCacheBackend
{
    private static readonly HybridCacheEntryOptions _readOnly = new()
    {
        Flags = HybridCacheEntryFlags.DisableLocalCacheWrite | HybridCacheEntryFlags.DisableDistributedCacheWrite,
    };

    /// <inheritdoc />
    public ValueTask<Failure?> TryGetManyAsync(ReadOnlyMemory<string> keys, Memory<IReadOnlyList<Subscription>?> found, CancellationToken ct) =>
        SubscriptionCacheBatch.TryGetManyAsync(keys, found, ReadAsync, ErrorOf, ct);

    /// <inheritdoc />
    public ValueTask<Failure?> SetManyAsync(IReadOnlyList<SubscriptionCacheEntry> entries, TimeSpan expiration, CancellationToken ct) =>
        SubscriptionCacheBatch.SetManyAsync(entries, (entry, token) => SetAsync(entry, expiration, token), ErrorOf, ct);

    /// <inheritdoc />
    public async ValueTask<Failure?> RemoveByTagAsync(string tag, CancellationToken ct)
    {
        try
        {
            await cache.RemoveByTagAsync(tag, ct);
            return null;
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    /// <summary>
    /// HybridCache has no read method without a factory, so the read gives a factory that returns no value, with the flags
    /// that store nothing for a miss.
    /// </summary>
    private async ValueTask<IReadOnlyList<Subscription>?> ReadAsync(string key, CancellationToken ct)
    {
        var entry = await cache.GetOrCreateAsync(SubscriptionCacheFormat.KeyOf(key), static _ => ValueTask.FromResult<HybridCacheSubscriptionEntry?>(null), _readOnly, null, ct);
        return entry?.Subscriptions;
    }

    private async ValueTask SetAsync(SubscriptionCacheEntry entry, TimeSpan expiration, CancellationToken ct) =>
        await cache.SetAsync(
            SubscriptionCacheFormat.KeyOf(entry.Key), new HybridCacheSubscriptionEntry(entry.Subscriptions), new HybridCacheEntryOptions { Expiration = expiration },
            entry.Tags, ct);

    private static Failure ErrorOf(Exception exception, CancellationToken ct) =>
        exception is OperationCanceledException && ct.IsCancellationRequested
            ? new Failure(FailureTypes.OperationCancelled, "The HybridCache call was cancelled.", exception)
            : new Failure(FailureTypes.Unavailable, $"HybridCache failed with {exception.GetType().Name}.", exception);
}
