using System.Collections.Concurrent;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Domain.Caching;

/// <summary>
/// The default backend of the cache of the stored tenants (D412): each list in this process, until its expiration on the
/// clock of <see cref="TimeProvider"/>. It is thread-safe.
/// </summary>
// ponytail: one process only; UseFusionTenantCache with a backplane makes a change count in each process at once
internal sealed class InMemoryTenantCacheBackend(TimeProvider time) : ITenantCacheBackend
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public ValueTask<ErrorOr<IReadOnlyList<TenantEntry>?>> TryGetTenantListAsync(string key, CancellationToken ct) =>
        ValueTask.FromResult(ErrorOr<IReadOnlyList<TenantEntry>?>.ForValue(
            _entries.TryGetValue(key, out var entry) && time.GetUtcNow() < entry.ExpiresAt ? entry.Tenants : null));

    public ValueTask<Error?> SetTenantListAsync(string key, IReadOnlyList<TenantEntry> tenants, TimeSpan expiration, CancellationToken ct)
    {
        _entries[key] = new Entry(tenants, time.GetUtcNow() + expiration);
        return ValueTask.FromResult<Error?>(null);
    }

    public ValueTask<Error?> RemoveAsync(string key, CancellationToken ct)
    {
        _entries.TryRemove(key, out _);
        return ValueTask.FromResult<Error?>(null);
    }

    private sealed record Entry(IReadOnlyList<TenantEntry> Tenants, DateTimeOffset ExpiresAt);
}
