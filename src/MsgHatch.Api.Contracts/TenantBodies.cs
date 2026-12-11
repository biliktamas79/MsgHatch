using System.Text.Json.Serialization;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Api.Contracts;

/// <summary>The body of <c>PUT {prefix}/{tenant}</c> (section 4.26, D394). The tenant goes into the path.</summary>
/// <remarks>The body refuses a member that the record does not have (D477). So a client writes a later optional member only when its value is not null.</remarks>
/// <param name="Revision">The expected revision of the stored tenant, or 0 for a new tenant (D79).</param>
/// <param name="DisplayName">The name of the tenant for a person, or null.</param>
/// <param name="Description">The description of the tenant, or null.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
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
/// <param name="Tenant">The tenant id.</param>
/// <param name="DisplayName">The name of the tenant for a person, or null.</param>
/// <param name="Description">The description of the tenant, or null.</param>
/// <param name="Revision">The revision of the entry (D79).</param>
/// <param name="LastModifiedAtUtc">The time of the last save.</param>
public sealed record TenantEntryResponse(string Tenant, string? DisplayName, string? Description, int Revision, DateTime LastModifiedAtUtc)
{
    /// <summary>Gives the body of a tenant (D228).</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The entry is null.</exception>
    public static TenantEntryResponse From(TenantEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new TenantEntryResponse(entry.Tenant.Value, entry.DisplayName, entry.Description, entry.Revision, entry.LastModifiedAtUtc);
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
/// <param name="Items">The tenants of the page.</param>
/// <param name="Next">The id of the last tenant, the cursor of the next page, or null when the page has fewer tenants than the limit.</param>
[Equatable]
public sealed partial record TenantPageResponse([property: SequenceEquality] IReadOnlyList<TenantEntryResponse> Items, string? Next)
{
    /// <summary>Gives the body of a page (D228).</summary>
    /// <param name="page">The page.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The page is null.</exception>
    public static TenantPageResponse From(TenantPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return new TenantPageResponse([.. page.Items.Select(TenantEntryResponse.From)], page.Next?.Value);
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
