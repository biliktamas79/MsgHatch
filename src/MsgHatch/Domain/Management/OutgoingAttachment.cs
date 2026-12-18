namespace MsgHatch.Domain.Management;

/// <summary>
/// One attachment file of an outgoing message for a download (D617): the file name and the content type of the message, and
/// the bytes. The caller disposes <see cref="Content"/>.
/// </summary>
/// <param name="FileName">The file name that the message shows.</param>
/// <param name="ContentType">The content type, for example <c>application/pdf</c>.</param>
/// <param name="Content">The stream of the bytes of the file.</param>
public sealed record OutgoingAttachment(string FileName, string ContentType, Stream Content);
