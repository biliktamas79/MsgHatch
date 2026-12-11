using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Subscriptions.Api.Contracts;

/// <summary>One page of the subscriptions in the body of <c>GET {prefix}</c> (D377).</summary>
[Equatable]
public sealed partial record SubscriptionPageResponse
{
    /// <summary>The subscriptions of the page, in the order of the id.</summary>
    [SequenceEquality]
    public required IReadOnlyList<SubscriptionResponse> Items { get; init; }

    /// <summary>The id of the last subscription, the cursor of the next page, or null for the last page.</summary>
    public required Guid? Next { get; init; }

    /// <summary>Gives the body of a page (D228).</summary>
    /// <param name="page">The page.</param>
    /// <param name="registry">The content type registry, which gives the JSON of the settings types.</param>
    /// <returns>The body.</returns>
    public static SubscriptionPageResponse From(SubscriptionPage page, IContentTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(registry);
        return new SubscriptionPageResponse { Items = [.. page.Items.Select(subscription => SubscriptionResponse.From(subscription, registry))], Next = page.Next };
    }

    /// <summary>
    /// Gives the page of the body. No list, a null item, or an item that is not valid gives
    /// <see cref="FailureTypes.SerializationFailed"/> (D228).
    /// </summary>
    /// <param name="registry">The content type registry, which gives the settings types of the channels.</param>
    /// <returns>The page, or an error.</returns>
    public FailureOr<SubscriptionPage> ToPage(IContentTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        if (Items is null)
        {
            return WireValues.Invalid("A page must have the field items as a list. It is null.");
        }

        var items = new Subscription[Items.Count];
        for (var index = 0; index < items.Length; index++)
        {
            var subscription = Items[index] is { } item ? item.ToSubscription(registry) : WireValues.Invalid($"Each item of a page must be a subscription. Item {index + 1} of {Items.Count} is null.");
            if (subscription.IsFailure)
            {
                return subscription.Failure;
            }

            items[index] = subscription.Value;
        }

        return new SubscriptionPage(items, Next);
    }
}
