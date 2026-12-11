using System.Buffers;
using System.Runtime.CompilerServices;
using MsgHatch.Domain.Failures;
using ZiggyCreatures.Caching.Fusion;

namespace MsgHatch.Subscriptions.Caching.FusionCache;

/// <summary>
/// The subscription cache backend on the named FusionCache <see cref="CacheName"/> (section 4.15, D39). It keeps each list
/// as the bytes of the format of the cached subscriptions, so a distributed level of the named FusionCache stores the
/// lists with each serializer of FusionCache (D387). The key of each entry ends with the version of that format. While the
/// memory level keeps the bytes of an entry, the backend reads them one time only (D152). With a FusionCache backplane,
/// an invalidation also reaches the other instances. An entry gets the default entry options of the named FusionCache,
/// with the expiration of the cache options as its duration (C-11). FusionCache reads and keeps one key in one call, so a
/// batch runs at most 16 calls at the same time (D553). Each exception of FusionCache becomes a <see cref="Failure"/>. It
/// is thread-safe.
/// </summary>
/// <param name="caches">The FusionCache provider of the host.</param>
/// <param name="settingsJson">The serializer of the channel settings.</param>
internal sealed class FusionCacheSubscriptionBackend(IFusionCacheProvider caches, ChannelSettingsJson settingsJson) : ISubscriptionCacheBackend
{
    /// <summary>The name of the FusionCache of the subscriptions. The default FusionCache of the host stays apart.</summary>
    public const string CacheName = "MsgHatch.Subscriptions";

    private readonly IFusionCache _cache = caches.GetCache(CacheName);

    private readonly ConditionalWeakTable<byte[], IReadOnlyList<Subscription>> _listsOfTheBytesInMemory = new();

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
            await _cache.RemoveByTagAsync(tag, null, ct);
            return null;
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    private async ValueTask<IReadOnlyList<Subscription>?> ReadAsync(string key, CancellationToken ct)
    {
        var cached = await _cache.TryGetAsync<byte[]>(SubscriptionCacheFormat.KeyOf(key), null, ct);
        return cached.HasValue ? ReadOnceWhileInMemory(cached.Value) : null;
    }

    private async ValueTask SetAsync(SubscriptionCacheEntry entry, TimeSpan expiration, CancellationToken ct)
    {
        var json = new ArrayBufferWriter<byte>();
        SubscriptionCacheFormat.Write(json, entry.Subscriptions, settingsJson);
        await _cache.SetAsync<byte[]>(SubscriptionCacheFormat.KeyOf(entry.Key), [.. json.WrittenSpan], _cache.CreateEntryOptions(duration: expiration), entry.Tags, ct);
    }

    private IReadOnlyList<Subscription> ReadOnceWhileInMemory(byte[] json)
    {
        if (!_listsOfTheBytesInMemory.TryGetValue(json, out var subscriptions))
        {
            subscriptions = SubscriptionCacheFormat.Read(new ReadOnlySequence<byte>(json), settingsJson);
            _listsOfTheBytesInMemory.AddOrUpdate(json, subscriptions);
        }

        return subscriptions;
    }

    private static Failure ErrorOf(Exception exception, CancellationToken ct) =>
        exception is OperationCanceledException && ct.IsCancellationRequested
            ? new Failure(FailureTypes.OperationCancelled, "The FusionCache call was cancelled.", exception)
            : new Failure(FailureTypes.Unavailable, $"FusionCache failed with {exception.GetType().Name}.", exception);
}
