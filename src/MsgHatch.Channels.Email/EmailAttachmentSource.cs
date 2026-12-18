namespace MsgHatch.Channels.Email;

/// <summary>
/// A file of the host for an email (D607), which the selector of <c>WithAttachments</c> gives for a payload. The composer
/// saves the bytes in the attachment store, and keeps the key of each source of one compose call by reference, so one
/// source that all routes share gets one save.
/// </summary>
public sealed record EmailAttachmentSource
{
    /// <summary>The file name that the email shows: 1 to 255 characters, no control character, and no <c>/</c> or <c>\</c> (D610).</summary>
    public required string FileName { get; init; }

    /// <summary>The content type in the form <c>type/subtype</c>, for example <c>application/pdf</c>.</summary>
    public required string ContentType { get; init; }

    /// <summary>The bytes of the file.</summary>
    public required ReadOnlyMemory<byte> Content { get; init; }
}
