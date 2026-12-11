using Microsoft.Extensions.Caching.Hybrid;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Subscriptions.Caching.Hybrid;

/// <summary>
/// The subscription cache backend on <see cref="HybridCache"/> (section 4.15, D39). It keeps each list in a
/// <see cref="HybridCacheSubscriptionEntry"/> (D152), which a distributed level of HybridCache stores in the format of the
/// cached subscriptions (D387). The key of each entry ends with the version of that format. Each exception of HybridCache
/// becomes a <see cref="Failure"/>. It is thread-safe.
/// </summary>
/// <param name="cache">The HybridCache of the host.</param>
public sealed class HybridCacheSubscriptionBackend(HybridCache cache) : ISubscriptionCacheBackend
{
    private static readonly HybridCacheEntryOptions _readOnly = new()
    {
        Flags = HybridCacheEntryFlags.DisableLocalCacheWrite | HybridCacheEntryFlags.DisableDistributedCacheWrite,
    };

    /// <inheritdoc />
    public async ValueTask<FailureOr<IReadOnlyList<Subscription>?>> TryGetAsync(string key, CancellationToken ct)
    {
        try
        {
            var entry = await cache.GetOrCreateAsync(SubscriptionCacheFormat.KeyOf(key), static _ => ValueTask.FromResult<HybridCacheSubscriptionEntry?>(null), _readOnly, null, ct);
            return FailureOr<IReadOnlyList<Subscription>?>.ForValue(entry?.Subscriptions);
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
            await cache.SetAsync(SubscriptionCacheFormat.KeyOf(key), new HybridCacheSubscriptionEntry(subscriptions), new HybridCacheEntryOptions { Expiration = expiration }, tags, ct);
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
            await cache.RemoveByTagAsync(tag, ct);
            return null;
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    private static Failure ErrorOf(Exception exception, CancellationToken ct) =>
        exception is OperationCanceledException && ct.IsCancellationRequested
            ? new Failure(FailureTypes.OperationCancelled, "The HybridCache call was cancelled.", exception)
            : new Failure(FailureTypes.Unavailable, $"HybridCache failed with {exception.GetType().Name}.", exception);
}
