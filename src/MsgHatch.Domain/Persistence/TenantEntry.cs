using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>One tenant of the tenant registry (D391, section 4.26).</summary>
/// <param name="Tenant">The id of the tenant.</param>
/// <param name="DisplayName">The name of the tenant for a person, or null.</param>
/// <param name="Description">The description of the tenant, or null.</param>
/// <param name="Revision">The revision of the entry (D79).</param>
/// <param name="LastModifiedAtUtc">The time of the last save.</param>
public sealed record TenantEntry(TenantId Tenant, string? DisplayName, string? Description, int Revision, DateTime LastModifiedAtUtc);
