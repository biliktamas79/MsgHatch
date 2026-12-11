using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Management;

/// <summary>The number of the messages of one message type, one channel, one status, and one test flag (D164).</summary>
public readonly record struct MessageCount
{
    /// <summary>The message type.</summary>
    public required MessageType Type { get; init; }

    /// <summary>The channel, or null for the inbox.</summary>
    public required ChannelId? Channel { get; init; }

    /// <summary>The status.</summary>
    public required DeliveryStatus Status { get; init; }

    /// <summary>True for the messages with <see cref="MessageFlags.Test"/>.</summary>
    public required bool Test { get; init; }

    /// <summary>The number of messages.</summary>
    public required int Count { get; init; }

    /// <summary>
    /// The earliest next try time of the counted messages, only for the status <see cref="DeliveryStatus.Pending"/>.
    /// </summary>
    public required DateTime? OldestDueAtUtc { get; init; }

    /// <summary>
    /// Counts the messages for a store that reads them into memory: one row for each message type, channel, status, and
    /// test flag.
    /// </summary>
    /// <param name="messages">The message type, the channel, the delivery state, and the flags of each counted message.</param>
    /// <returns>The rows.</returns>
    public static IReadOnlyList<MessageCount> Of(
        IEnumerable<(MessageType Type, ChannelId? Channel, DeliveryState Delivery, MessageFlags Flags)> messages) =>
    [
        .. messages
            .GroupBy(static message => (message.Type, message.Channel, message.Delivery.Status, Test: message.Flags.HasFlag(MessageFlags.Test)))
            .Select(static group => new MessageCount
            {
                Type = group.Key.Type,
                Channel = group.Key.Channel,
                Status = group.Key.Status,
                Test = group.Key.Test,
                Count = group.Count(),
                OldestDueAtUtc = group.Key.Status == DeliveryStatus.Pending ? group.Min(static message => message.Delivery.NextTryAtUtc) : null,
            }),
    ];
}
