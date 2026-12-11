using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Domain.Management;

/// <summary>The page of a list of the tenants of the tenant registry (D377, D394), in the ordinal order of the ids.</summary>
public sealed record TenantQuery
{
    /// <summary>The maximum number of tenants of a page, 1 to 500.</summary>
    public int Limit { get; init; } = 100;

    /// <summary>The id of the last tenant of the page before, or null for the first page.</summary>
    public TenantId? After { get; init; }
}

/// <summary>One page of the tenants of the tenant registry, in the ordinal order of the ids (D377, D394).</summary>
/// <param name="Items">The tenants of the page.</param>
/// <param name="Next">The id of the last tenant, the cursor of the next page, or null when the page has fewer tenants than the limit.</param>
[Equatable]
public sealed partial record TenantPage([property: SequenceEquality] IReadOnlyList<TenantEntry> Items, TenantId? Next)
{
    /// <summary>
    /// Makes a page from the tenants in memory: it sorts them by the ordinal order of the ids, starts after the cursor of the
    /// query, and takes at most the limit of the query.
    /// </summary>
    /// <param name="tenants">The tenants.</param>
    /// <param name="query">The query.</param>
    /// <returns>The page.</returns>
    public static TenantPage Of(IEnumerable<TenantEntry> tenants, TenantQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var after = query.After?.Value;
        TenantEntry[] page =
        [
            .. tenants
                .Where(entry => after is null || string.CompareOrdinal(entry.Tenant.Value, after) > 0)
                .OrderBy(static entry => entry.Tenant.Value, StringComparer.Ordinal)
                .Take(query.Limit),
        ];
        return new TenantPage(page, page.Length > 0 && page.Length == query.Limit ? page[^1].Tenant : null);
    }
}
