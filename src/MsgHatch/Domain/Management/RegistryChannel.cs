using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Management;

/// <summary>
/// One channel of <see cref="IRegistryQueries"/> (D268): the values of <see cref="IMessageRegistry"/>, with the stored
/// settings on top, the revision of the stored entry, and the current state row of the channel (D278).
/// It has no settings type, so it can go over HTTP.
/// </summary>
public sealed record RegistryChannel
{
    /// <summary>The id of the channel, for example <c>Email</c>.</summary>
    public required ChannelId Id { get; init; }

    /// <summary>The display name, from the stored entry or from the code.</summary>
    public required string Name { get; init; }

    /// <summary>The description, or null.</summary>
    public required string? Description { get; init; }

    /// <summary>The features of the channel.</summary>
    public required ChannelFeatures Features { get; init; }

    /// <summary>False when the pipeline skips each route on the channel (D118).</summary>
    public required bool Enabled { get; init; }

    /// <summary>The revision of the stored entry, or 0 for no entry.</summary>
    public required int Revision { get; init; }

    /// <summary>
    /// The latest state row of the channel in the outbox dispatch store (D277), with its kind, its start, and the kind and
    /// the duration of the previous state, or null for a channel with no row, which was never down.
    /// </summary>
    public ChannelState? Current { get; init; }

    /// <summary>
    /// The stored entry of the channel, or null for no entry and in a host with no registry writer (D286). A null value of
    /// the entry is the value of the code.
    /// </summary>
    public ChannelEntry? Entry { get; init; }
}
