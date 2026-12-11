using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Api.Contracts;

/// <summary>The body of <c>PUT {prefix}/{tenant}</c> (section 4.26, D394). The tenant goes into the path.</summary>
/// <remarks>
/// The request context refuses a member that the record does not have (D549). So a later optional member has a default and
/// <c>[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]</c>, and a client that does not use it can call an older server.
/// </remarks>
/// <param name="Revision">The expected revision of the stored tenant, or 0 for a new tenant (D79).</param>
/// <param name="DisplayName">The name of the tenant for a person, or null.</param>
/// <param name="Description">The description of the tenant, or null.</param>
public sealed record TenantEntryRequest(int Revision, string? DisplayName = null, string? Description = null)
{
    /// <summary>Gives the body of a save of a tenant (D228, D394).</summary>
    /// <param name="entry">The entry with the expected revision.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The entry is null.</exception>
    public static TenantEntryRequest From(TenantEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new TenantEntryRequest(entry.Revision, entry.DisplayName, entry.Description);
    }
}

/// <summary>
/// One tenant of the tenant registry: the body of <c>GET {prefix}/{tenant}</c> and of the response of
/// <c>PUT {prefix}/{tenant}</c>, and an item of <c>GET {prefix}</c> (D394).
/// </summary>
public sealed record TenantEntryResponse
{
    /// <summary>The tenant id.</summary>
    public required string Tenant { get; init; }

    /// <summary>The name of the tenant for a person, or null.</summary>
    public required string? DisplayName { get; init; }

    /// <summary>The description of the tenant, or null.</summary>
    public required string? Description { get; init; }

    /// <summary>The revision of the entry (D79).</summary>
    public required int Revision { get; init; }

    /// <summary>The time of the last save.</summary>
    public required DateTime LastModifiedAtUtc { get; init; }

    /// <summary>Gives the body of a tenant (D228).</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The entry is null.</exception>
    public static TenantEntryResponse From(TenantEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new TenantEntryResponse
        {
            Tenant = entry.Tenant.Value,
            DisplayName = entry.DisplayName,
            Description = entry.Description,
            Revision = entry.Revision,
            LastModifiedAtUtc = entry.LastModifiedAtUtc,
        };
    }

    /// <summary>Gives the entry of the body. A tenant id that is not valid gives <see cref="FailureTypes.SerializationFailed"/> (D228).</summary>
    /// <returns>The entry, or an error.</returns>
    public FailureOr<TenantEntry> ToEntry()
    {
        var tenant = WireValues.TenantOf(Tenant);
        return tenant.IsFailure ? tenant.Failure
            : tenant.Value is not { } id ? WireValues.Invalid("A tenant of the response must have a tenant id, not null.")
            : new TenantEntry
            {
                Tenant = id,
                DisplayName = DisplayName,
                Description = Description,
                Revision = Revision,
                LastModifiedAtUtc = LastModifiedAtUtc,
            };
    }
}

/// <summary>One page of the tenants, in the ordinal order of the ids: the body of <c>GET {prefix}</c> (D377, D394).</summary>
[Equatable]
public sealed partial record TenantPageResponse
{
    /// <summary>The tenants of the page.</summary>
    [SequenceEquality]
    public required IReadOnlyList<TenantEntryResponse> Items { get; init; }

    /// <summary>The id of the last tenant, the cursor of the next page, or null when the page has fewer tenants than the limit.</summary>
    public required string? Next { get; init; }

    /// <summary>Gives the body of a page (D228).</summary>
    /// <param name="page">The page.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The page is null.</exception>
    public static TenantPageResponse From(TenantPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return new TenantPageResponse { Items = [.. page.Items.Select(TenantEntryResponse.From)], Next = page.Next?.Value };
    }

    /// <summary>Gives the page of the body. A tenant id that is not valid gives <see cref="FailureTypes.SerializationFailed"/> (D228).</summary>
    /// <returns>The page, or an error.</returns>
    public FailureOr<TenantPage> ToPage()
    {
        if (Items is null)
        {
            return WireValues.Invalid("A page of the response must have a list of tenants, not null.");
        }

        var items = new TenantEntry[Items.Count];
        for (var index = 0; index < items.Length; index++)
        {
            var entry = Items[index].ToEntry();
            if (entry.IsFailure)
            {
                return entry.Failure;
            }

            items[index] = entry.Value;
        }

        var next = WireValues.TenantOf(Next);
        return next.IsFailure ? next.Failure : new TenantPage(items, next.Value);
    }
}
