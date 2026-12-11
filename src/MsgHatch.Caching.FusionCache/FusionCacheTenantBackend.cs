using System.Buffers;
using System.Runtime.CompilerServices;
using MsgHatch.Domain.Caching;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;
using ZiggyCreatures.Caching.Fusion;

namespace MsgHatch.Caching.FusionCache;

/// <summary>
/// The tenant cache backend on the named FusionCache <see cref="CacheName"/> (D412, D413). It keeps each list as the bytes of
/// the format of the cached tenants, so a distributed level of the named FusionCache stores the list with each serializer of
/// FusionCache. The key of each entry ends with the version of that format. While the memory level keeps the bytes of an
/// entry, the backend reads them one time only. With a FusionCache backplane, a remove also reaches the other processes.
/// Each exception of FusionCache becomes a <see cref="Failure"/>. It is thread-safe.
/// </summary>
/// <param name="caches">The FusionCache provider of the host.</param>
internal sealed class FusionCacheTenantBackend(IFusionCacheProvider caches) : ITenantCacheBackend
{
    /// <summary>The name of the FusionCache of the tenants. The default FusionCache of the host stays apart.</summary>
    public const string CacheName = "MsgHatch.Tenants";

    private readonly IFusionCache _cache = caches.GetCache(CacheName);

    private readonly ConditionalWeakTable<byte[], IReadOnlyList<TenantEntry>> _listsOfTheBytesInMemory = new();

    /// <inheritdoc />
    public async ValueTask<FailureOr<IReadOnlyList<TenantEntry>?>> TryGetTenantListAsync(string key, CancellationToken ct)
    {
        try
        {
            var cached = await _cache.TryGetAsync<byte[]>(TenantCacheFormat.KeyOf(key), token: ct);
            return FailureOr<IReadOnlyList<TenantEntry>?>.ForValue(cached.HasValue ? ReadOnceWhileInMemory(cached.Value) : null);
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    /// <inheritdoc />
    public async ValueTask<Failure?> SetTenantListAsync(string key, IReadOnlyList<TenantEntry> tenants, TimeSpan expiration, CancellationToken ct)
    {
        try
        {
            await _cache.SetAsync(TenantCacheFormat.KeyOf(key), TenantCacheFormat.WriteTenantList(tenants), _cache.CreateEntryOptions(duration: expiration), token: ct);
            return null;
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    /// <inheritdoc />
    public async ValueTask<Failure?> RemoveAsync(string key, CancellationToken ct)
    {
        try
        {
            await _cache.RemoveAsync(TenantCacheFormat.KeyOf(key), token: ct);
            return null;
        }
        catch (Exception exception)
        {
            return ErrorOf(exception, ct);
        }
    }

    private IReadOnlyList<TenantEntry> ReadOnceWhileInMemory(byte[] json)
    {
        if (!_listsOfTheBytesInMemory.TryGetValue(json, out var tenants))
        {
            tenants = TenantCacheFormat.ReadTenantList(new ReadOnlySequence<byte>(json));
            _listsOfTheBytesInMemory.AddOrUpdate(json, tenants);
        }

        return tenants;
    }

    private static Failure ErrorOf(Exception exception, CancellationToken ct) =>
        exception is OperationCanceledException && ct.IsCancellationRequested
            ? new Failure(FailureTypes.OperationCancelled, "The FusionCache call was cancelled.", exception)
            : new Failure(FailureTypes.Unavailable, $"FusionCache failed with {exception.GetType().Name}.", exception);
}
