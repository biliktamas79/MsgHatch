using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Management;

/// <summary>A received message with no content: no event and no payload value (D109, D112).</summary>
public sealed record ReceivedMessageSummary
{
    /// <summary>The delivery state. <c>LastError</c> can contain the error message of a provider.</summary>
    public required DeliveryState Delivery { get; init; }

    /// <summary>The tenant, or null for no tenant.</summary>
    public required TenantId? Tenant { get; init; }

    /// <summary>The message type.</summary>
    public required MessageType Type { get; init; }

    /// <summary>The contract version of the domain event.</summary>
    public required int ContentVersion { get; init; }

    /// <summary>The flags.</summary>
    public required MessageFlags Flags { get; init; }

    /// <summary>Gives the summary of a received message.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The summary.</returns>
    public static ReceivedMessageSummary Of(ReceivedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return new()
        {
            Delivery = message.Delivery,
            Tenant = message.Tenant,
            Type = message.Type,
            ContentVersion = message.ContentVersion,
            Flags = message.Flags,
        };
    }
}
