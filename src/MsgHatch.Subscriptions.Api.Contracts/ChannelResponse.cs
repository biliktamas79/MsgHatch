using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Subscriptions.Api.Contracts;

/// <summary>One registered channel in the body of <c>GET {prefix}/channels</c> (D77).</summary>
public sealed record ChannelResponse
{
    /// <summary>The id of the channel, for example <c>Email</c>.</summary>
    public required string Id { get; init; }

    /// <summary>The display name.</summary>
    public required string Name { get; init; }

    /// <summary>The features, as one text, for example <c>"Languages, RichText"</c> (D155).</summary>
    public required ChannelFeatures Features { get; init; }

    /// <summary>The optional description.</summary>
    public required string? Description { get; init; }

    /// <summary>False when the pipeline skips each route on the channel (D118).</summary>
    public required bool Enabled { get; init; }

    /// <summary>Gives the body of a channel descriptor (D228).</summary>
    /// <param name="channel">The channel descriptor.</param>
    /// <returns>The body.</returns>
    public static ChannelResponse From(ChannelDescriptor channel)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return new ChannelResponse { Id = channel.Id.Name, Name = channel.Name, Features = channel.Features, Description = channel.Description, Enabled = channel.Enabled };
    }

    /// <summary>
    /// Gives the channel descriptor of the body, with the settings type of the newest entry <c>Settings:{channel}</c> of the
    /// registry of the host, or <see cref="ChannelSettings"/> when the host registers none (D229). A value that is not valid
    /// gives <see cref="FailureTypes.SerializationFailed"/>.
    /// </summary>
    /// <param name="registry">The content type registry, which gives the settings type of the channel.</param>
    /// <returns>The channel descriptor, or an error.</returns>
    public FailureOr<ChannelDescriptor> ToChannelDescriptor(IContentTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        var id = WireValues.ChannelOf(Id);
        return id.IsFailure ? id.Failure
            : Name is null ? WireValues.Invalid($"The channel {id.Value.Name} must have the field name. It is null.")
            : new WireChannelDescriptor(id.Value, Name, Features, Description, Enabled, SettingsJson.SettingsTypeOf(registry, id.Value));
    }

    private sealed record WireChannelDescriptor(
        Domain.Identity.ChannelId Id, string Name, ChannelFeatures Features, string? Description, bool Enabled, Type Settings)
        : ChannelDescriptor(Id, Name, Features, Description, Enabled)
    {
        public override Type SettingsType => Settings;
    }
}
