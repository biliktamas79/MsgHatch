namespace MsgHatch.Data.EFCore.Registry;

/// <summary>A row of the table <c>TenantEntry</c>: one tenant of the tenant registry (D391).</summary>
internal sealed class TenantEntryRow
{
    public string Tenant { get; set; } = string.Empty;

    public string? DisplayName { get; set; }

    public string? Description { get; set; }

    public int Revision { get; set; }

    public DateTime LastModifiedAtUtc { get; set; }
}
