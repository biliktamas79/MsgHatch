using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Domain.Caching;

/// <summary>
/// The cache of the stored tenants that the caching wrapper uses (D412): the backend with the key and the expiration of
/// <see cref="TenantCacheOptions"/>, and a generation that each change counts. A read that started before a change removes
/// the list that it set, so the cache keeps no list from before the change. A backend error never fails a call: the wrapper
/// reads the store, and the error goes to the log with the event 2931.
/// </summary>
internal sealed class TenantCache(ITenantCacheBackend backend, IOptions<TenantCacheOptions> options, ILogger<TenantCache> logger) : ITenantCache
{
    private long _generation;

    /// <summary>The count of the changes. A read takes it before it reads the store.</summary>
    public long Generation => Interlocked.Read(ref _generation);

    private string Key => options.Value.KeyPrefix;

    /// <summary>Gives the cached list, or null for a miss or a backend error.</summary>
    public async ValueTask<IReadOnlyList<TenantEntry>?> TryGetAsync(CancellationToken ct)
    {
        var cached = await backend.TryGetAsync(Key, ct);
        if (cached.IsError)
        {
            LogFailure(nameof(backend.TryGetAsync), cached.Error);
            return null;
        }

        return cached.Value;
    }

    /// <summary>
    /// Sets the list that a read of the store gave, and removes it again when a change counted after
    /// <paramref name="generation"/>. Either the read sees the new generation here, or the remove of the change comes after
    /// this set.
    /// </summary>
    public async ValueTask SetAsync(IReadOnlyList<TenantEntry> tenants, long generation, CancellationToken ct)
    {
        LogFailure(nameof(backend.SetAsync), await backend.SetAsync(Key, tenants, options.Value.Expiration, ct));
        if (Generation != generation)
        {
            LogFailure(nameof(backend.RemoveAsync), await backend.RemoveAsync(Key, ct));
        }
    }

    /// <summary>Counts a change of the tenants and removes the list, with no error for the caller.</summary>
    public async ValueTask ChangedAsync(CancellationToken ct) => LogFailure(nameof(backend.RemoveAsync), await InvalidateAsync(ct));

    public ValueTask<Error?> InvalidateAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref _generation);
        return backend.RemoveAsync(Key, ct);
    }

    public ValueTask<Error?> InvalidateAsync(TenantId tenant, CancellationToken ct) => InvalidateAsync(ct);

    private void LogFailure(string operation, Error? error)
    {
        if (error is not null)
        {
            logger.TenantCacheBackendFailed(operation, error.Type.Code, error.Type.Name, error.Message);
        }
    }
}
