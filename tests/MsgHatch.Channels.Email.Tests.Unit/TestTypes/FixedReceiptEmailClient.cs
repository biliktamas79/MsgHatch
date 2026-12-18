using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email.Tests.Unit.TestTypes;

/// <summary>An email client that the DI container creates, for the setup method with a client type.</summary>
public sealed class FixedReceiptEmailClient : IEmailClient
{
    public static readonly PublishReceipt Receipt = new("fixed-1");

    public ValueTask<FailureOr<PublishReceipt>> SendAsync(Guid messageId, EmailMessage message, IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct) =>
        ValueTask.FromResult<FailureOr<PublishReceipt>>(Receipt);

    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);
}
