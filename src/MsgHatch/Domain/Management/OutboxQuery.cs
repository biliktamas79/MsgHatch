using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Management;

/// <summary>
/// The filters of a query of the outgoing messages of one tenant (section 4.19). A null filter matches each value. A
/// message matches when it matches all given filters.
/// </summary>
[Equatable]
public sealed partial record OutboxQuery
{
    /// <summary>The ids, or null for each id.</summary>
    [SequenceEquality]
    public IReadOnlyList<Guid>? Ids { get; init; }

    /// <summary>The status, or null for each status.</summary>
    public DeliveryStatus? Status { get; init; }

    /// <summary>The message type, or null for each message type.</summary>
    public MessageType? Type { get; init; }

    /// <summary>The channel, or null for each channel.</summary>
    public ChannelId? Channel { get; init; }

    /// <summary>The delivery target, or null for each target.</summary>
    public DeliveryTarget? Target { get; init; }

    /// <summary>The id of the event that gave the message, or null.</summary>
    public Guid? SourceMessageId { get; init; }

    /// <summary>The earliest creation time, included, or null.</summary>
    public DateTime? CreatedFromUtc { get; init; }

    /// <summary>The creation time that ends the range, not included, or null.</summary>
    public DateTime? CreatedToUtc { get; init; }

    /// <summary>Matches only the pending messages whose next try time is before it, or null.</summary>
    public DateTime? DueBeforeUtc { get; init; }

    /// <summary>False leaves out the messages with <see cref="MessageFlags.Test"/>.</summary>
    public bool IncludeTest { get; init; }

    /// <summary>The maximum number of messages of a page, 1 to 500.</summary>
    public int Limit { get; init; } = 50;

    /// <summary>The cursor of the last message of the previous page, or null for the first page.</summary>
    public MessageCursor? After { get; init; }

    /// <summary>Tells whether an outgoing message matches the filters, for a store that reads the messages into memory. It does not check the cursor.</summary>
    /// <param name="message">The message.</param>
    /// <returns>True when the message matches.</returns>
    public bool Matches(OutgoingMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return (Ids is null || Ids.Contains(message.Delivery.Id))
            && (Type is null || Type == message.Type)
            && (Channel is null || Channel == message.Channel)
            && (Target is null || Target == message.Target)
            && (SourceMessageId is null || SourceMessageId == message.SourceMessageId)
            && QueryFilters.Match(message.Delivery, message.Flags, Status, CreatedFromUtc, CreatedToUtc, DueBeforeUtc, IncludeTest);
    }
}
