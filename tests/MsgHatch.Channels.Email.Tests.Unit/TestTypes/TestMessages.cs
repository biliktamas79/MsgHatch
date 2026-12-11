using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Channels.Email.Tests.Unit.TestTypes;

/// <summary>
/// Shared by the email tests: a valid received message, a valid email, and a valid outgoing email, with named parameters
/// for the values that tests vary.
/// </summary>
public static class TestMessages
{
    public static readonly DateTime CreatedAtUtc = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static ReceivedMessage<TEvent> AReceivedMessage<TEvent>(
        TEvent domainEvent, TenantId? tenant = null, MessageFlags flags = MessageFlags.None) =>
        new(
            SchemaVersion: 1, ADeliveryState(), tenant, new MessageType("TestEvent"), ContentVersion: 1, flags, TraceParent: null,
            domainEvent);

    public static EmailMessage AnEmail(
        IReadOnlyList<EmailAddress>? to = null,
        string subject = "Order 1001 shipped",
        IReadOnlyList<EmailAddress>? cc = null,
        IReadOnlyList<EmailAddress>? bcc = null,
        IReadOnlyList<EmailAddress>? replyTo = null,
        EmailAddress? from = null) =>
        new()
        {
            To = to ?? [new EmailAddress("client1@example.com")],
            Subject = subject,
            HtmlBody = "<p>Order 1001</p>",
            TextBody = "Order 1001",
            From = from,
            Cc = cc,
            Bcc = bcc,
            ReplyTo = replyTo,
        };

    public static OutgoingMessage<EmailMessage> AnOutgoingEmail(
        EmailMessage? email = null, Guid? id = null, TenantId? tenant = null, MessageFlags flags = MessageFlags.None) =>
        new(
            SchemaVersion: 1, ADeliveryState(id), SourceMessageId: Guid.NewGuid(), tenant, new MessageType("TestEvent"), EmailChannel.Id,
            new DeliveryTarget(DeliveryTargetKind.User, "u1"), "Email:OrderEmail", ContentVersion: 1, flags, TraceParent: null,
            Trace: null, email ?? AnEmail());

    private static DeliveryState ADeliveryState(Guid? id = null) =>
        new()
        {
            Id = id ?? Guid.NewGuid(),
            Status = DeliveryStatus.Pending,
            TryCount = 0,
            MaxTryCount = 8,
            CreatedAtUtc = CreatedAtUtc,
            LastTryAtUtc = null,
            NextTryAtUtc = CreatedAtUtc,
            LeaseUntilUtc = null,
            ExpiresAtUtc = null,
            LastError = null,
        };
}
