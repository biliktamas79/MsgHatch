using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Management;

/// <summary>
/// One message type of <see cref="IRegistryQueries"/> (D268): the values of <see cref="IMessageRegistry"/>, with the
/// stored settings on top, and the revision of the stored entry. It has no event type, so it can go over HTTP.
/// </summary>
[Equatable]
public sealed partial record RegistryMessageType
{
    /// <summary>The message type.</summary>
    public required MessageType Type { get; init; }

    /// <summary>The display name, from the stored entry or from the code, or null.</summary>
    public required string? DisplayName { get; init; }

    /// <summary>The description, or null.</summary>
    public required string? Description { get; init; }

    /// <summary>The channels of the registrations of the message type.</summary>
    [SequenceEquality]
    public required IReadOnlyList<ChannelId> Channels { get; init; }

    /// <summary>False when the pipeline stores nothing for the message type (D118).</summary>
    public required bool Enabled { get; init; }

    /// <summary>The channels on which the pipeline skips the routes of the message type.</summary>
    [SequenceEquality]
    public required IReadOnlyList<ChannelId> DisabledChannels { get; init; }

    /// <summary>The revision of the stored entry, or 0 for no entry.</summary>
    public required int Revision { get; init; }

    /// <summary>
    /// The stored entry of the message type, or null for no entry and in a host with no registry writer (D286). A null value
    /// of the entry is the value of the code.
    /// </summary>
    public MessageTypeEntry? Entry { get; init; }
}
