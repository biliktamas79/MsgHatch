using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The commands of the tenant registry (D394, D395). The tenants belong to the whole system, so a command of a tenant key
/// gives <see cref="FailureTypes.Rejected"/>. A caller must not await one returned <see cref="ValueTask{TResult}"/> two times.
/// </summary>
public interface ITenantCommands
{
    /// <summary>
    /// Saves a tenant. The <see cref="TenantEntry.Revision"/> of the entry is the expected revision, and 0 means a new tenant
    /// (D79). The save ignores <see cref="TenantEntry.LastModifiedAtUtc"/>.
    /// </summary>
    /// <param name="entry">The entry with the expected revision.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The saved entry with its new revision, <see cref="FailureTypes.Rejected"/> for the commands of a tenant key,
    /// <see cref="FailureTypes.ValidationFailed"/> for an entry that breaks <see cref="TenantEntryRules"/>,
    /// <see cref="FailureTypes.NotFound"/> for a host with no tenant registry store, <see cref="FailureTypes.Conflict"/> when the stored
    /// revision is not the expected revision, or the error of the store.
    /// </returns>
    ValueTask<FailureOr<TenantEntry>> SaveTenantAsync(TenantEntry entry, CancellationToken ct);

    /// <summary>
    /// Deletes a tenant (D395). The delete removes the entry only: the messages, the subscriptions, and the templates of the
    /// tenant stay in their storage. A delete of an unknown tenant succeeds.
    /// </summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// Null, <see cref="FailureTypes.Rejected"/> for the commands of a tenant key, <see cref="FailureTypes.ValidationFailed"/> for
    /// <c>default(TenantId)</c>, <see cref="FailureTypes.NotFound"/> for a host with no tenant registry store, or the error of the
    /// store.
    /// </returns>
    ValueTask<Failure?> DeleteTenantAsync(TenantId tenant, CancellationToken ct);
}
