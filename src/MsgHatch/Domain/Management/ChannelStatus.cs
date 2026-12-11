using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Management;

/// <summary>The state of one registered channel in all tenants, because a channel is global (D106, D164).</summary>
public sealed record ChannelStatus
{
    /// <summary>The descriptor of the channel.</summary>
    public required ChannelDescriptor Descriptor { get; init; }

    /// <summary>The down state, or null when the channel is up.</summary>
    public required ChannelDown? Down { get; init; }

    /// <summary>The number of pending real messages.</summary>
    public required int Pending { get; init; }

    /// <summary>The number of pending test messages.</summary>
    public required int PendingTest { get; init; }

    /// <summary>The earliest next try time of all pending messages, or null with no pending message.</summary>
    public required DateTime? OldestDueAtUtc { get; init; }
}
