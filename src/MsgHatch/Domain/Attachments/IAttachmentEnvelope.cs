namespace MsgHatch.Domain.Attachments;

/// <summary>
/// A channel envelope with attachment files, for example an email (D617). The core reads the files of an outgoing message
/// through this interface, because it knows no channel envelope.
/// </summary>
/// <remarks>
/// The page of an outgoing message of <c>MsgHatch.AdminUI.Blazor</c> reads the names of the files from the JSON of the stored
/// envelope: the member <c>attachments</c>, with the member <c>fileName</c> in each item, in the order of <see cref="Attachments"/>,
/// as the JSON of an email has them. An envelope with another JSON shape gets the download route, but no download button.
/// </remarks>
public interface IAttachmentEnvelope
{
    /// <summary>Gets the attachment files in their order, or null for none.</summary>
    IReadOnlyList<IAttachmentReference>? Attachments { get; }
}
