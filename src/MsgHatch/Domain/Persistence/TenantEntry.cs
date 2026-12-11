using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>One tenant of the tenant registry (D391, section 4.26).</summary>
public sealed record TenantEntry
{
    /// <summary>The id of the tenant.</summary>
    public required TenantId Tenant { get; init; }

    /// <summary>The name of the tenant for a person, or null.</summary>
    public required string? DisplayName { get; init; }

    /// <summary>The description of the tenant, or null.</summary>
    public required string? Description { get; init; }

    /// <summary>The revision of the entry (D79).</summary>
    public required int Revision { get; init; }

    /// <summary>The time of the last save.</summary>
    public required DateTime LastModifiedAtUtc { get; init; }
}
