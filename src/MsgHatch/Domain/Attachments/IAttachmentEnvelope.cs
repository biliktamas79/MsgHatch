namespace MsgHatch.Domain.Attachments;

/// <summary>
/// A channel envelope with attachment files, for example an email (D617). The core reads the files of an outgoing message
/// through this interface, because it knows no channel envelope.
/// </summary>
public interface IAttachmentEnvelope
{
    /// <summary>Gets the attachment files in their order, or null for none.</summary>
    IReadOnlyList<IAttachmentReference>? Attachments { get; }
}
