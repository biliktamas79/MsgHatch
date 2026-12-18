using System.ComponentModel.DataAnnotations;

namespace MsgHatch.Data.FileSystem;

/// <summary>The settings of the file attachment store (section 4.4, D604).</summary>
public sealed class FileAttachmentStoreOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:FileAttachments</c>, by default
    /// <c>MsgHatch:FileAttachments</c>.
    /// </summary>
    public const string SectionKey = "FileAttachments";

    /// <summary>
    /// The root folder of the attachment files. It holds personal data, and must be the same folder for each process that
    /// composes and each process that sends, for example a shared volume.
    /// </summary>
    [Required]
    public string RootPath { get; set; } = string.Empty;
}
