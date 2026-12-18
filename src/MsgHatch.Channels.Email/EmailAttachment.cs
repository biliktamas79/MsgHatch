using MsgHatch.Domain.Attachments;

namespace MsgHatch.Channels.Email;

/// <summary>
/// One attachment of a stored email (D612): the file name and the content type that the email shows, the length of the
/// file, and the key of the file in the attachment store. The outbox keeps only this reference, never the bytes (D604).
/// </summary>
public sealed record EmailAttachment : IAttachmentReference
{
    /// <summary>The file name that the email shows. It can hold personal data, so no log record has it.</summary>
    public required string FileName { get; init; }

    /// <summary>The content type, for example <c>application/pdf</c>.</summary>
    public required string ContentType { get; init; }

    /// <summary>The length of the file in bytes. The send checks it against the stored file (D611).</summary>
    public required long Length { get; init; }

    /// <summary>The key of the file in the attachment store.</summary>
    public required string Key { get; init; }
}
