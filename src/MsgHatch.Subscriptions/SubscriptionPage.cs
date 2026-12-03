namespace MsgHatch.Subscriptions;

/// <summary>One page of the stored subscriptions, in the order of the id (D377).</summary>
/// <param name="Items">The subscriptions of the page.</param>
/// <param name="Next">
/// The id of the last subscription, the cursor of the next page, or null when the page has fewer subscriptions than the limit.
/// </param>
[Equatable]
public sealed partial record SubscriptionPage([property: SequenceEquality] IReadOnlyList<Subscription> Items, Guid? Next)
{
    /// <summary>
    /// Makes a page for a store that reads the subscriptions into memory: it sorts them by the id as the text of the format
    /// D, compared ordinal, starts after the cursor of the query, and takes at most the limit of the query.
    /// </summary>
    /// <param name="subscriptions">The subscriptions that match the filters of the query.</param>
    /// <param name="query">The query.</param>
    /// <returns>The page.</returns>
    public static SubscriptionPage Of(IEnumerable<Subscription> subscriptions, SubscriptionQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var after = query.After?.ToString("D");
        Subscription[] page =
        [
            .. subscriptions
                .Select(static subscription => (Subscription: subscription, Id: subscription.Id.ToString("D")))
                .Where(pair => after is null || string.CompareOrdinal(pair.Id, after) > 0)
                .OrderBy(static pair => pair.Id, StringComparer.Ordinal)
                .Take(query.Limit)
                .Select(static pair => pair.Subscription),
        ];
        return new SubscriptionPage(page, page.Length > 0 && page.Length == query.Limit ? page[^1].Id : null);
    }
}
