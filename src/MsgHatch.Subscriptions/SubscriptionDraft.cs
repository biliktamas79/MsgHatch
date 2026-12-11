using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Subscriptions;

/// <summary>The input of a create or an update of a subscription (section 4.17).</summary>
public sealed record SubscriptionDraft
{
    /// <summary>The owner, with its level.</summary>
    public required SubscriptionOwner Owner { get; init; }

    /// <summary>The message type.</summary>
    public required MessageType Type { get; init; }

    /// <summary>A channel subscription or an opt-out.</summary>
    public required SubscriptionKind Kind { get; init; }

    /// <summary>The channel, or null for an opt-out for all channels.</summary>
    public required ChannelId? Channel { get; init; }

    /// <summary>The settings of the channel, or null for an opt-out.</summary>
    public required ChannelSettings? Settings { get; init; }

    /// <summary>The recipients, or null for the scope users.</summary>
    public SubscriptionRecipients? Recipients { get; init; }

    /// <summary>True for a mandatory subscription (D88).</summary>
    public bool Mandatory { get; init; }
}
