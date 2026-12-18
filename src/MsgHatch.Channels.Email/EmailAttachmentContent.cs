namespace MsgHatch.Channels.Email;

/// <summary>
/// One attachment of an email at the send (D611): the file name and the content type of the envelope, and the stream of
/// the file. The email transport opens the stream before the send, and disposes it after the send. A client reads it one
/// time from its start, and does not dispose it.
/// </summary>
/// <param name="FileName">The file name that the email shows. It can hold personal data, so no log record has it.</param>
/// <param name="ContentType">The content type, for example <c>application/pdf</c>.</param>
/// <param name="Content">The stream of the file.</param>
public sealed record EmailAttachmentContent(string FileName, string ContentType, Stream Content);
