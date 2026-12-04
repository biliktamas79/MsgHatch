using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// The tenant registry in memory, for tests, demos, and a host with no database (D119, D391). <c>UseInMemoryStores</c>
/// registers it. It is not durable: a restart loses each entry.
/// </summary>
// ponytail: not durable and for one process, use a storage package for production
public sealed class InMemoryTenantRegistryStore : ITenantRegistryStore
{
    private readonly Lock _lock = new();
    private readonly Dictionary<TenantId, TenantEntry> _tenants = [];

    /// <inheritdoc />
    public ValueTask<ErrorOr<IReadOnlyList<TenantEntry>>> GetTenantsAsync(CancellationToken ct)
    {
        lock (_lock)
        {
            return ValueTask.FromResult(ErrorOr<IReadOnlyList<TenantEntry>>.ForValue(
                [.. _tenants.Values.OrderBy(static entry => entry.Tenant.Value, StringComparer.Ordinal)]));
        }
    }

    /// <inheritdoc />
    public ValueTask<ErrorOr<TenantEntry?>> GetTenantAsync(TenantId tenant, CancellationToken ct)
    {
        lock (_lock)
        {
            return ValueTask.FromResult(ErrorOr<TenantEntry?>.ForValue(_tenants.GetValueOrDefault(tenant)));
        }
    }

    /// <inheritdoc />
    public ValueTask<Error?> SaveTenantAsync(TenantEntry entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_lock)
        {
            var stored = _tenants.TryGetValue(entry.Tenant, out var current) ? current.Revision : 0;
            if (stored != entry.Revision - 1)
            {
                return ValueTask.FromResult<Error?>(new Error(
                    Errors.Conflict,
                    $"The stored revision of the tenant {entry.Tenant.Value} is {stored}, not the expected {entry.Revision - 1}. Read the tenant again, and repeat the change."));
            }

            _tenants[entry.Tenant] = entry;
            return ValueTask.FromResult<Error?>(null);
        }
    }

    /// <inheritdoc />
    public ValueTask<Error?> DeleteTenantAsync(TenantId tenant, CancellationToken ct)
    {
        lock (_lock)
        {
            _tenants.Remove(tenant);
            return ValueTask.FromResult<Error?>(null);
        }
    }
}
