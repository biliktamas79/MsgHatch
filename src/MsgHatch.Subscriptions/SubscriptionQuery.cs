using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions;

/// <summary>
/// The filters and the page of a list of stored subscriptions (D377). A null filter matches each value. A page is in the
/// order of the id as the text of the format D, compared ordinal.
/// </summary>
public sealed record SubscriptionQuery
{
    /// <summary>The message type.</summary>
    public MessageType? Type { get; init; }

    /// <summary>The company of a company owner.</summary>
    public CompanyId? Company { get; init; }

    /// <summary>The user of a user owner.</summary>
    public UserId? User { get; init; }

    /// <summary>The level of the owner.</summary>
    public SubscriptionLevel? Level { get; init; }

    /// <summary>The kind: a channel subscription or an opt-out (D560).</summary>
    public SubscriptionKind? Kind { get; init; }

    /// <summary>The channel. An opt-out for all channels has no channel, so it matches no channel filter (D560).</summary>
    public ChannelId? Channel { get; init; }

    /// <summary>The mandatory flag (D560).</summary>
    public bool? Mandatory { get; init; }

    /// <summary>The maximum number of subscriptions of a page, 1 to 500.</summary>
    public int Limit { get; init; } = 100;

    /// <summary>The id of the last subscription of the page before, or null for the first page.</summary>
    public Guid? After { get; init; }

    /// <summary>Checks the filters of the query, for a store that reads the subscriptions into memory. It ignores the page.</summary>
    /// <param name="subscription">The subscription.</param>
    /// <returns>True when the subscription matches each filter.</returns>
    public bool Matches(Subscription subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        return (Type is null || subscription.Type == Type)
            && (Company is null || subscription.Owner.Company == Company)
            && (User is null || subscription.Owner.User == User)
            && (Level is null || subscription.Owner.Level == Level)
            && (Kind is null || subscription.Kind == Kind)
            && (Channel is null || subscription.Channel == Channel)
            && (Mandatory is null || subscription.Mandatory == Mandatory);
    }
}
