using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Api.Contracts;

/// <summary>One channel in the body of <c>GET {prefix}/channels</c> (section 4.20, D270, D278).</summary>
public sealed record RegistryChannelResponse
{
    /// <summary>The id of the channel, for example <c>Email</c>.</summary>
    public required string Id { get; init; }

    /// <summary>The display name, from the entry or from the code.</summary>
    public required string Name { get; init; }

    /// <summary>The description, or null.</summary>
    public required string? Description { get; init; }

    /// <summary>The features, as one text (D155).</summary>
    public required ChannelFeatures Features { get; init; }

    /// <summary>False when the pipeline skips each route on the channel (D118).</summary>
    public required bool Enabled { get; init; }

    /// <summary>The revision of the stored entry, or 0 for no entry.</summary>
    public required int Revision { get; init; }

    /// <summary>
    /// The latest state row of the channel, or null for a channel with no row, which was never down. A body with no value is a
    /// channel with no row.
    /// </summary>
    public ChannelStateResponse? Current { get; init; }

    /// <summary>The stored entry of the channel, or null for no entry (D286).</summary>
    public ChannelEntryResponse? Entry { get; init; }

    /// <summary>Gives the body of a channel of the registry queries (D228).</summary>
    /// <param name="channel">The channel.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The channel is null.</exception>
    public static RegistryChannelResponse From(RegistryChannel channel)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return new RegistryChannelResponse
        {
            Id = channel.Id.Name,
            Name = channel.Name,
            Description = channel.Description,
            Features = channel.Features,
            Enabled = channel.Enabled,
            Revision = channel.Revision,
            Current = channel.Current is { } current ? ChannelStateResponse.From(current) : null,
            Entry = channel.Entry is { } entry ? ChannelEntryResponse.From(entry) : null,
        };
    }

    /// <summary>Gives the channel of the body. A value that is not valid gives <see cref="FailureTypes.SerializationFailed"/> (D228).</summary>
    /// <returns>The channel, or an error.</returns>
    public FailureOr<RegistryChannel> ToChannel()
    {
        var id = WireValues.ChannelOf(Id);
        var current = Current?.ToState();
        var entry = Entry?.ToEntry();
        return id.IsFailure ? id.Failure
            : Name is null ? WireValues.Invalid($"The channel {Id} of the response must have a name, not null.")
            : current is { IsFailure: true } ? current.Value.Failure
            : entry is { IsFailure: true } ? entry.Value.Failure
            : new RegistryChannel
            {
                Id = id.Value,
                Name = Name,
                Description = Description,
                Features = Features,
                Enabled = Enabled,
                Revision = Revision,
                Current = current?.Value,
                Entry = entry?.Value,
            };
    }
}

/// <summary>
/// The down state of a channel (D106), in the bodies of the registry channels and of the delivery channel status (D278).
/// </summary>
public sealed record ChannelDownResponse
{
    /// <summary>Why the channel is down.</summary>
    public required ChannelDownReason Reason { get; init; }

    /// <summary>The start of the down state.</summary>
    public required DateTime SinceUtc { get; init; }

    /// <summary>The time of the next health check, only for the reason <c>Errors</c>.</summary>
    public required DateTime? NextCheckAtUtc { get; init; }

    /// <summary>The code of the last transient error, only for the reason <c>Errors</c>.</summary>
    public required int? ErrorCode { get; init; }

    /// <summary>The name of the last transient error, only for the reason <c>Errors</c>.</summary>
    public required string? ErrorName { get; init; }

    /// <summary>The text of the person, only for the reason <c>Operator</c>.</summary>
    public required string? Note { get; init; }

    /// <summary>Gives the body of a down state (D228).</summary>
    /// <param name="down">The down state.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The down state is null.</exception>
    public static ChannelDownResponse From(ChannelDown down)
    {
        ArgumentNullException.ThrowIfNull(down);
        return new ChannelDownResponse
        {
            Reason = down.Reason,
            SinceUtc = down.SinceUtc,
            NextCheckAtUtc = down.NextCheckAtUtc,
            ErrorCode = down.ErrorCode,
            ErrorName = down.ErrorName,
            Note = down.Note,
        };
    }

    /// <summary>Gives the down state of the body for its channel.</summary>
    /// <param name="channel">The channel of the body that holds this body.</param>
    /// <returns>The down state.</returns>
    public ChannelDown ToDown(ChannelId channel) => new()
    {
        Channel = channel,
        Reason = Reason,
        SinceUtc = SinceUtc,
        NextCheckAtUtc = NextCheckAtUtc,
        ErrorCode = ErrorCode,
        ErrorName = ErrorName,
        Note = Note,
    };
}

/// <summary>One state row in the body of <c>GET {prefix}/channels/{channel}/history</c> (D277, D278).</summary>
public sealed record ChannelStateResponse
{
    /// <summary>The id of the channel.</summary>
    public required string Channel { get; init; }

    /// <summary>The version of the row in its channel.</summary>
    public required int Version { get; init; }

    /// <summary>Up or down.</summary>
    public required ChannelStateKind Kind { get; init; }

    /// <summary>The start of the state.</summary>
    public required DateTime SinceUtc { get; init; }

    /// <summary>The kind of the previous state, or null for the version 1.</summary>
    public required ChannelStateKind? PreviousKind { get; init; }

    /// <summary>The duration of the previous state in whole milliseconds, or null for the version 1.</summary>
    public required long? PreviousDurationMs { get; init; }

    /// <summary>Why the channel is down, only for <c>Down</c>.</summary>
    public required ChannelDownReason? Reason { get; init; }

    /// <summary>The time of the next health check, only for the reason <c>Errors</c>.</summary>
    public required DateTime? NextCheckAtUtc { get; init; }

    /// <summary>The code of the last transient error, only for the reason <c>Errors</c>.</summary>
    public required int? ErrorCode { get; init; }

    /// <summary>The name of the last transient error, only for the reason <c>Errors</c>.</summary>
    public required string? ErrorName { get; init; }

    /// <summary>The text of the person, only for the reason <c>Operator</c>.</summary>
    public required string? Note { get; init; }

    /// <summary>Gives the body of a state row (D228).</summary>
    /// <param name="row">The state row.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The row is null.</exception>
    public static ChannelStateResponse From(ChannelState row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new ChannelStateResponse
        {
            Channel = row.Channel.Name,
            Version = row.Version,
            Kind = row.Kind,
            SinceUtc = row.SinceUtc,
            PreviousKind = row.PreviousKind,
            PreviousDurationMs = (long?)row.PreviousDuration?.TotalMilliseconds,
            Reason = row.Reason,
            NextCheckAtUtc = row.NextCheckAtUtc,
            ErrorCode = row.ErrorCode,
            ErrorName = row.ErrorName,
            Note = row.Note,
        };
    }

    /// <summary>
    /// Gives the state row of the body. A channel name that is not valid, or a <c>Down</c> row with no reason, gives
    /// <see cref="FailureTypes.SerializationFailed"/> (D228).
    /// </summary>
    /// <returns>The state row, or an error.</returns>
    public FailureOr<ChannelState> ToState()
    {
        var channel = WireValues.ChannelOf(Channel);
        return channel.IsFailure ? channel.Failure
            : Kind == ChannelStateKind.Down && Reason is null ? WireValues.Invalid($"A Down state row must have a reason, not null. The row {Version} of the channel {Channel} has none.")
            : new ChannelState
            {
                Channel = channel.Value,
                Version = Version,
                Kind = Kind,
                SinceUtc = SinceUtc,
                PreviousKind = PreviousKind,
                PreviousDuration = PreviousDurationMs is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : null,
                Reason = Reason,
                NextCheckAtUtc = NextCheckAtUtc,
                ErrorCode = ErrorCode,
                ErrorName = ErrorName,
                Note = Note,
            };
    }
}

/// <summary>The body of <c>POST {prefix}/channels/{channel}/check</c> (section 4.20, D283).</summary>
public sealed record ChannelCheckResponse
{
    /// <summary>The channel name.</summary>
    public required string Channel { get; init; }

    /// <summary>The code of the error of the health check, or null when the check gave no error.</summary>
    public required int? ErrorCode { get; init; }

    /// <summary>The name of the error of the health check, or null when the check gave no error.</summary>
    public required string? ErrorName { get; init; }

    /// <summary>True when the check added a state row of the channel.</summary>
    public required bool Changed { get; init; }

    /// <summary>Gives the body of a channel check (D228).</summary>
    /// <param name="check">The result of the check.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The check is null.</exception>
    public static ChannelCheckResponse From(ChannelCheck check)
    {
        ArgumentNullException.ThrowIfNull(check);
        return new ChannelCheckResponse { Channel = check.Channel.Name, ErrorCode = check.ErrorCode, ErrorName = check.ErrorName, Changed = check.Changed };
    }

    /// <summary>
    /// Gives the check of the body. A channel name that is not valid, or an error code with no error name or an error name
    /// with no error code, gives <see cref="FailureTypes.SerializationFailed"/> (D228).
    /// </summary>
    /// <returns>The check, or an error.</returns>
    public FailureOr<ChannelCheck> ToCheck()
    {
        var channel = WireValues.ChannelOf(Channel);
        return channel.IsFailure ? channel.Failure
            : ErrorCode is null != ErrorName is null ? WireValues.Invalid($"A failed check must have both an error code and an error name, and a passed check neither. The check of the channel {Channel} has only one of them.")
            : new ChannelCheck(channel.Value, ErrorCode, ErrorName, Changed);
    }
}

/// <summary>One message type in the body of <c>GET {prefix}/message-types</c> (section 4.20, D270).</summary>
[Equatable]
public sealed partial record RegistryMessageTypeResponse
{
    /// <summary>The message type name.</summary>
    public required string Name { get; init; }

    /// <summary>The display name, or null.</summary>
    public required string? DisplayName { get; init; }

    /// <summary>The description, or null.</summary>
    public required string? Description { get; init; }

    /// <summary>The names of the registered channels of the message type.</summary>
    [SequenceEquality]
    public required IReadOnlyList<string> Channels { get; init; }

    /// <summary>False when the pipeline stores nothing for the message type (D118).</summary>
    public required bool Enabled { get; init; }

    /// <summary>The names of the channels on which the pipeline skips its routes.</summary>
    [SequenceEquality]
    public required IReadOnlyList<string> DisabledChannels { get; init; }

    /// <summary>The revision of the stored entry, or 0 for no entry.</summary>
    public required int Revision { get; init; }

    /// <summary>The stored entry of the message type, or null for no entry (D286).</summary>
    public MessageTypeEntryResponse? Entry { get; init; }

    /// <summary>Gives the body of a message type of the registry queries (D228).</summary>
    /// <param name="type">The message type.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The message type is null.</exception>
    public static RegistryMessageTypeResponse From(RegistryMessageType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return new RegistryMessageTypeResponse
        {
            Name = type.Type.Name,
            DisplayName = type.DisplayName,
            Description = type.Description,
            Channels = [.. type.Channels.Select(static channel => channel.Name)],
            Enabled = type.Enabled,
            DisabledChannels = [.. type.DisabledChannels.Select(static channel => channel.Name)],
            Revision = type.Revision,
            Entry = type.Entry is { } entry ? MessageTypeEntryResponse.From(entry) : null,
        };
    }

    /// <summary>Gives the message type of the body. A value that is not valid gives <see cref="FailureTypes.SerializationFailed"/> (D228).</summary>
    /// <returns>The message type, or an error.</returns>
    public FailureOr<RegistryMessageType> ToMessageType()
    {
        var type = WireValues.MessageTypeOf(Name);
        var channels = WireValues.ChannelsOf(Channels);
        var disabled = WireValues.ChannelsOf(DisabledChannels);
        var entry = Entry?.ToEntry();
        return (type.Failure ?? channels.Failure ?? disabled.Failure ?? entry?.Failure) is { } invalid
            ? invalid
            : new RegistryMessageType
            {
                Type = type.Value,
                DisplayName = DisplayName,
                Description = Description,
                Channels = channels.Value,
                Enabled = Enabled,
                DisabledChannels = disabled.Value,
                Revision = Revision,
                Entry = entry?.Value,
            };
    }
}

/// <summary>
/// The stored entry of a channel: the body of the response of <c>PUT {prefix}/channels/{channel}</c>, and the entry of a
/// channel in the body of <c>GET {prefix}/channels</c> (D286).
/// </summary>
public sealed record ChannelEntryResponse
{
    /// <summary>The id of the channel.</summary>
    public required string Channel { get; init; }

    /// <summary>The display name, or null for the name of the code.</summary>
    public required string? DisplayName { get; init; }

    /// <summary>The description, or null for the description of the code.</summary>
    public required string? Description { get; init; }

    /// <summary>False when the pipeline skips each route on the channel.</summary>
    public required bool Enabled { get; init; }

    /// <summary>The revision of the entry.</summary>
    public required int Revision { get; init; }

    /// <summary>The time of the save.</summary>
    public required DateTime LastModifiedAtUtc { get; init; }

    /// <summary>Gives the body of a saved entry (D228).</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The entry is null.</exception>
    public static ChannelEntryResponse From(ChannelEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new ChannelEntryResponse
        {
            Channel = entry.Channel.Name,
            DisplayName = entry.DisplayName,
            Description = entry.Description,
            Enabled = entry.Enabled,
            Revision = entry.Revision,
            LastModifiedAtUtc = entry.LastModifiedAtUtc,
        };
    }

    /// <summary>Gives the entry of the body. A channel name that is not valid gives <see cref="FailureTypes.SerializationFailed"/> (D228).</summary>
    /// <returns>The entry, or an error.</returns>
    public FailureOr<ChannelEntry> ToEntry()
    {
        var channel = WireValues.ChannelOf(Channel);
        return channel.IsFailure ? channel.Failure : new ChannelEntry(channel.Value, DisplayName, Description, Enabled, Revision, LastModifiedAtUtc);
    }
}

/// <summary>
/// The stored entry of a message type: the body of the response of <c>PUT {prefix}/message-types/{type}</c>, and the entry of
/// a message type in the body of <c>GET {prefix}/message-types</c> (D286).
/// </summary>
[Equatable]
public sealed partial record MessageTypeEntryResponse
{
    /// <summary>The message type name.</summary>
    public required string Type { get; init; }

    /// <summary>The display name, or null for the display name of the code.</summary>
    public required string? DisplayName { get; init; }

    /// <summary>The description, or null for the description of the code.</summary>
    public required string? Description { get; init; }

    /// <summary>False when the pipeline stores nothing for the message type.</summary>
    public required bool Enabled { get; init; }

    /// <summary>The names of the channels on which the pipeline skips its routes.</summary>
    [SequenceEquality]
    public required IReadOnlyList<string> DisabledChannels { get; init; }

    /// <summary>The revision of the entry.</summary>
    public required int Revision { get; init; }

    /// <summary>The time of the save.</summary>
    public required DateTime LastModifiedAtUtc { get; init; }

    /// <summary>Gives the body of a saved entry (D228).</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentNullException">The entry is null.</exception>
    public static MessageTypeEntryResponse From(MessageTypeEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new MessageTypeEntryResponse
        {
            Type = entry.Type.Name,
            DisplayName = entry.DisplayName,
            Description = entry.Description,
            Enabled = entry.Enabled,
            DisabledChannels = [.. entry.DisabledChannels.Select(static channel => channel.Name)],
            Revision = entry.Revision,
            LastModifiedAtUtc = entry.LastModifiedAtUtc,
        };
    }

    /// <summary>
    /// Gives the entry of the body. A message type name or a channel name that is not valid, or no list of disabled channels,
    /// gives <see cref="FailureTypes.SerializationFailed"/> (D228).
    /// </summary>
    /// <returns>The entry, or an error.</returns>
    public FailureOr<MessageTypeEntry> ToEntry()
    {
        var type = WireValues.MessageTypeOf(Type);
        var disabled = WireValues.ChannelsOf(DisabledChannels);
        return (type.Failure ?? disabled.Failure) is { } invalid
            ? invalid
            : new MessageTypeEntry(type.Value, DisplayName, Description, Enabled, disabled.Value, Revision, LastModifiedAtUtc);
    }
}
