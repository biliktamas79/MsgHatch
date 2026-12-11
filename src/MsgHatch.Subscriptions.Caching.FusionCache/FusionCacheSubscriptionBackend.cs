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
/// with the expiration of the cache options as its duration (C-11). Each exception of FusionCache becomes an
/// <see cref="Failure"/>. It is thread-safe.
/// </summary>
/// <param name="caches">The FusionCache provider of the host.</param>
/// <param name="settingsJson">The serializer of the channel settings.</param>
public sealed class FusionCacheSubscriptionBackend(IFusionCacheProvider caches, ChannelSettingsJson settingsJson) : ISubscriptionCacheBackend
{
    /// <summary>The name of the FusionCache of the subscriptions. The default FusionCache of the host stays apart.</summary>
    public const string CacheName = "MsgHatch.Subscriptions";

    private readonly IFusionCache _cache = caches.GetCache(CacheName);

    private readonly ConditionalWeakTable<byte[], IReadOnlyList<Subscription>> _listsOfTheBytesInMemory = new();

    /// <inheritdoc />
    public async ValueTask<FailureOr<IReadOnlyList<Subscription>?>> TryGetAsync(string key, CancellationToken ct)
    {
        try
        {
            var cached = await _cache.TryGetAsync<byte[]>(SubscriptionCacheFormat.KeyOf(key), null, ct);
            return FailureOr<IReadOnlyList<Subscription>?>.ForValue(cached.HasValue ? ReadOnceWhileInMemory(cached.Value) : null);
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    /// <inheritdoc />
    public async ValueTask<Failure?> SetAsync(
        string key, IReadOnlyList<Subscription> subscriptions, IReadOnlyList<string> tags, TimeSpan expiration,
        CancellationToken ct)
    {
        try
        {
            var json = new ArrayBufferWriter<byte>();
            SubscriptionCacheFormat.Write(json, subscriptions, settingsJson);
            await _cache.SetAsync<byte[]>(SubscriptionCacheFormat.KeyOf(key), [.. json.WrittenSpan], _cache.CreateEntryOptions(duration: expiration), tags, ct);
            return null;
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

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
