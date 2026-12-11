using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Management;

/// <summary>An outgoing message with no content: no envelope, no address, and no payload value (D109, D112).</summary>
public sealed record OutgoingMessageSummary
{
    /// <summary>The delivery state. <c>LastError</c> can contain the error message of a provider.</summary>
    public required DeliveryState Delivery { get; init; }

    /// <summary>The id of the event that gave the message.</summary>
    public required Guid SourceMessageId { get; init; }

    /// <summary>The tenant, or null for no tenant.</summary>
    public required TenantId? Tenant { get; init; }

    /// <summary>The message type of the event.</summary>
    public required MessageType Type { get; init; }

    /// <summary>The channel.</summary>
    public required ChannelId Channel { get; init; }

    /// <summary>The delivery target of the route.</summary>
    public required DeliveryTarget Target { get; init; }

    /// <summary>The content type of the channel envelope.</summary>
    public required string ContentType { get; init; }

    /// <summary>The contract version of the channel envelope.</summary>
    public required int ContentVersion { get; init; }

    /// <summary>The flags.</summary>
    public required MessageFlags Flags { get; init; }

    /// <summary>Gives the summary of an outgoing message.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The summary.</returns>
    public static OutgoingMessageSummary Of(OutgoingMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return new()
        {
            Delivery = message.Delivery,
            SourceMessageId = message.SourceMessageId,
            Tenant = message.Tenant,
            Type = message.Type,
            Channel = message.Channel,
            Target = message.Target,
            ContentType = message.ContentType,
            ContentVersion = message.ContentVersion,
            Flags = message.Flags,
        };
    }
}
