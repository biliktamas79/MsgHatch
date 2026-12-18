using System.ComponentModel.DataAnnotations;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The limits of the attachments of one email (D610). An email that breaks a limit fails alone with
/// <c>FailureTypes.ValidationFailed</c>. Each email registration with attachments shares them.
/// </summary>
public sealed class EmailAttachmentOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:EmailAttachments</c>, by default
    /// <c>MsgHatch:EmailAttachments</c>.
    /// </summary>
    public const string SectionKey = "EmailAttachments";

    /// <summary>The most attachments of one email.</summary>
    [Range(1, 100)]
    public int MaxCount { get; set; } = 10;

    /// <summary>
    /// The most bytes of all attachments of one email, by default 10 MiB. Amazon SES and Resend allow 40 MB for each email
    /// after the Base64 encoding, which adds a third, and many mail servers accept less.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int MaxTotalBytes { get; set; } = 10_485_760;
}
