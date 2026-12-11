using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The down state of one channel in the outbox dispatch store, for all publisher instances of the channel (D106).
/// A channel with no down state is up. All times are UTC.
/// </summary>
public sealed record ChannelDown
{
    /// <summary>The channel.</summary>
    public required ChannelId Channel { get; init; }

    /// <summary>Why the channel is down.</summary>
    public required ChannelDownReason Reason { get; init; }

    /// <summary>The start of the down state.</summary>
    public required DateTime SinceUtc { get; init; }

    /// <summary>The time of the next health check, only for the reason <see cref="ChannelDownReason.Errors"/>.</summary>
    public required DateTime? NextCheckAtUtc { get; init; }

    /// <summary>The code of the last transient error, only for the reason <see cref="ChannelDownReason.Errors"/>.</summary>
    public required int? ErrorCode { get; init; }

    /// <summary>The name of the last transient error, only for the reason <see cref="ChannelDownReason.Errors"/>.</summary>
    public required string? ErrorName { get; init; }

    /// <summary>
    /// The text of the person, at most 500 characters, only for the reason <see cref="ChannelDownReason.Operator"/>.
    /// </summary>
    public required string? Note { get; init; }
}
