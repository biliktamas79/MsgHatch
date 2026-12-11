using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// Keeps the tenants of the whole system, not of a tenant (D114, D391). A save writes the entry only when the stored
/// revision is the revision of the entry minus 1, and a missing entry has the revision 0. Else it gives
/// <see cref="Errors.Conflict"/> (D79). A delete of an unknown tenant succeeds. The ids compare with the ordinal case, so two
/// ids that differ only in case are two tenants.
/// </summary>
public interface ITenantRegistryStore
{
    /// <summary>Reads all entries.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The entries in the ordinal order of the ids, or the error of the storage.</returns>
    ValueTask<ErrorOr<IReadOnlyList<TenantEntry>>> GetTenantsAsync(CancellationToken ct);

    /// <summary>Reads the entry of one tenant, with a lookup by the key in the storage.</summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The entry, null for an unknown tenant, or the error of the storage.</returns>
    ValueTask<ErrorOr<TenantEntry?>> GetTenantAsync(TenantId tenant, CancellationToken ct);

    /// <summary>Writes an entry when the stored revision is <c>entry.Revision - 1</c>.</summary>
    /// <param name="entry">The entry with its new revision.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, <see cref="Errors.Conflict"/> for another stored revision, or the error of the storage.</returns>
    ValueTask<Error?> SaveTenantAsync(TenantEntry entry, CancellationToken ct);

    /// <summary>Deletes the entry of a tenant. A delete of an unknown tenant succeeds.</summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null, or the error of the storage.</returns>
    ValueTask<Error?> DeleteTenantAsync(TenantId tenant, CancellationToken ct);
}
