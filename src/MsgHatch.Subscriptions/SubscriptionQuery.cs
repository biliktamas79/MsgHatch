using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions;

/// <summary>
/// The filters and the page of a list of stored subscriptions (D377). A null filter matches each value. A page is in the
/// order of the id as the text of the format D, compared ordinal.
/// </summary>
/// <param name="Type">The message type.</param>
/// <param name="Company">The company of a company owner.</param>
/// <param name="User">The user of a user owner.</param>
/// <param name="Level">The level of the owner.</param>
/// <param name="Limit">The maximum number of subscriptions of a page, 1 to 500.</param>
/// <param name="After">The id of the last subscription of the page before, or null for the first page.</param>
public sealed record SubscriptionQuery(
    MessageType? Type = null, CompanyId? Company = null, UserId? User = null, SubscriptionLevel? Level = null, int Limit = 100,
    Guid? After = null)
{
    /// <summary>Checks the filters of the query, for a store that reads the subscriptions into memory. It ignores the page.</summary>
    /// <param name="subscription">The subscription.</param>
    /// <returns>True when the subscription matches each filter.</returns>
    public bool Matches(Subscription subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        return (Type is null || subscription.Type == Type)
            && (Company is null || subscription.Owner.Company == Company)
            && (User is null || subscription.Owner.User == User)
            && (Level is null || subscription.Owner.Level == Level);
    }
}
