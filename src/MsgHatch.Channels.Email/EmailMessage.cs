using System.Text.Json.Serialization;
using MsgHatch.Domain.Attachments;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The channel envelope of an email: the rendered email, with no copy of the payload (D17). It has at least one body.
/// Each address is an <see cref="EmailAddress"/> (D355, D389).
/// </summary>
[Equatable]
public sealed partial record EmailMessage : IAttachmentEnvelope
{
    /// <summary>The addresses of the recipients, at least one (D353).</summary>
    [SequenceEquality]
    public required IReadOnlyList<EmailAddress> To { get; init; }

    /// <summary>The subject.</summary>
    public required string Subject { get; init; }

    /// <summary>The html body, or null.</summary>
    public required string? HtmlBody { get; init; }

    /// <summary>The text body, or null.</summary>
    public string? TextBody { get; init; }

    /// <summary>The sender address, or null for the sender of the email client.</summary>
    public EmailAddress? From { get; init; }

    /// <summary>The copy addresses, or null.</summary>
    [SequenceEquality]
    public IReadOnlyList<EmailAddress>? Cc { get; init; }

    /// <summary>The blind copy addresses, or null.</summary>
    [SequenceEquality]
    public IReadOnlyList<EmailAddress>? Bcc { get; init; }

    /// <summary>The addresses of a reply, or null for the sender.</summary>
    [SequenceEquality]
    public IReadOnlyList<EmailAddress>? ReplyTo { get; init; }

    /// <summary>
    /// The attachments, or null for none (D612). The JSON has no member for null, so the JSON of an email with no
    /// attachment does not change.
    /// </summary>
    [SequenceEquality]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<EmailAttachment>? Attachments { get; init; }

    /// <summary>Gets the attachments for the download of one file by the delivery queries (D617).</summary>
    IReadOnlyList<IAttachmentReference>? IAttachmentEnvelope.Attachments => Attachments;
}
