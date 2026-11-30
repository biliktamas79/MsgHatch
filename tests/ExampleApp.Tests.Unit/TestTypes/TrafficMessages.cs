using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Domain.Tests.Unit.TestTypes;

namespace ExampleApp.Tests.Unit.TestTypes;

/// <summary>The received and outgoing messages of the traffic tests, with a tenant, a target, a type, and a channel.</summary>
public static class TrafficMessages
{
    public static readonly TenantId North = new("north");
    public static readonly TenantId South = new("south");

    public static ReceivedMessage AReceivedMessage(TenantId? tenant = null, string type = "A", MessageFlags flags = MessageFlags.None) =>
        TestMessages.AReceivedMessage(new TestEvent("text"), tenant ?? North, flags: flags) with { Type = new MessageType(type) };

    public static OutgoingMessage AnOutgoingMessage(
        TenantId? tenant = null,
        DeliveryTargetKind kind = DeliveryTargetKind.User,
        string targetId = "1",
        string type = "A",
        string channel = "SignalR",
        MessageFlags flags = MessageFlags.None) =>
        TestMessages.AnOutgoingMessage(tenant: tenant ?? North, flags: flags, channel: new ChannelId(channel)) with
        {
            Target = new DeliveryTarget(kind, targetId),
            Type = new MessageType(type),
        };

    public static PublishTry ATry(PublishOutcome outcome = PublishOutcome.Succeeded) =>
        new(Guid.NewGuid(), TryNumber: 1, TestMessages.CreatedAtUtc, TestMessages.CreatedAtUtc, outcome, ProviderMessageId: null, ErrorCode: null, ErrorName: null, ErrorMessage: null);
}
