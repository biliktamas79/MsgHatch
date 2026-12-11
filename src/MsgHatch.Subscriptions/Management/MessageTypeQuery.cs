using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.Management;

/// <summary>The filters of the list of message types with their applied subscriptions (D81).</summary>
public sealed record MessageTypeQuery
{
    /// <summary>Only this message type, or null for each message type with a scope function.</summary>
    public MessageType? Type { get; init; }

    /// <summary>The company whose applied subscriptions the list gives.</summary>
    public CompanyId? Company { get; init; }

    /// <summary>The user whose applied subscriptions the list gives. The directory gives the company of the user.</summary>
    public UserId? User { get; init; }
}
