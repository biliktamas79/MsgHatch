namespace MsgHatch.Domain.Attachments;

/// <summary>
/// One attachment file of a channel envelope, which the attachment store keeps by its key (D604, D617), for example an
/// email attachment. The delivery queries read it for the download of one file of an outgoing message.
/// </summary>
public interface IAttachmentReference
{
    /// <summary>Gets the file name that the message shows.</summary>
    string FileName { get; }

    /// <summary>Gets the content type, for example <c>application/pdf</c>.</summary>
    string ContentType { get; }

    /// <summary>Gets the length of the file in bytes.</summary>
    long Length { get; }

    /// <summary>Gets the key of the file in the attachment store.</summary>
    string Key { get; }
}
