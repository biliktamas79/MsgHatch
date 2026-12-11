using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>Shared by the traffic tests: messages of a tenant, a type, a channel, and a target, and the try of a message.</summary>
public static class TrafficMessages
{
    public static OutgoingMessage<TestEnvelope> AnOutgoingMessage(
        string? tenant = "north",
        DeliveryTargetKind targetKind = DeliveryTargetKind.Company,
        string targetId = "100",
        string type = "A",
        string channel = "Test",
        MessageFlags flags = MessageFlags.None) =>
        TestMessages.AnOutgoingMessage(tenant: TenantOf(tenant), flags: flags, channel: new ChannelId(channel)) with
        {
            Type = new MessageType(type),
            Target = new DeliveryTarget(targetKind, targetId),
        };

    public static ReceivedMessage<TestEvent> AReceivedMessage(string? tenant = "north", string type = "A", MessageFlags flags = MessageFlags.None) =>
        TestMessages.AReceivedMessage(new TestEvent("text"), tenant: TenantOf(tenant), flags: flags) with { Type = new MessageType(type) };

    public static PublishTry ATry(OutgoingMessage message, PublishOutcome outcome = PublishOutcome.Succeeded) =>
        new()
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = 1,
            StartedAtUtc = TestHost.Start.UtcDateTime,
            FinishedAtUtc = TestHost.Start.UtcDateTime,
            Outcome = outcome,
            ProviderMessageId = null,
            ErrorCode = null,
            ErrorName = null,
            ErrorMessage = null,
        };

    private static TenantId? TenantOf(string? tenant) => tenant is null ? null : new TenantId(tenant);
}
