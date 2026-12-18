using System.ComponentModel.DataAnnotations;

namespace MsgHatch.Templates;

/// <summary>
/// The settings of the static files of the template administration (D617). The template manager refuses a larger file, and
/// the file routes of <c>MapMsgHatchTemplates</c> take it as the limit of a request body.
/// </summary>
public sealed class TemplateFileOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:TemplateFiles</c>, by default
    /// <c>MsgHatch:TemplateFiles</c>.
    /// </summary>
    public const string SectionKey = "TemplateFiles";

    /// <summary>The default of <see cref="MaxFileBytes"/>: 10 MiB, the default total size of the attachments of one email.</summary>
    public const int DefaultMaxFileBytes = 10 * 1024 * 1024;

    /// <summary>The limit of the bytes of one static file, 1 to 1,073,741,824.</summary>
    [Range(1, 1_073_741_824)]
    public int MaxFileBytes { get; set; } = DefaultMaxFileBytes;
}
