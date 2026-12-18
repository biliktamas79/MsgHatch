using System.Net.Http.Headers;

namespace MsgHatch.Channels.Email;

/// <summary>The rules of a file name and a content type of an attachment (D610).</summary>
internal static class EmailAttachmentRules
{
    public const int MaxFileNameLength = 255;

    public const string FileNameRule = "The file name of an attachment must have 1 to 255 characters, no control character, and no / or \\.";

    public const string ContentTypeRule = "The content type of an attachment must have the form type/subtype, for example application/pdf.";

    public static bool IsFileName(string? name) =>
        name is { Length: > 0 and <= MaxFileNameLength } && !name.Any(char.IsControl) && name.IndexOfAny(['/', '\\']) < 0;

    public static bool IsContentType(string? contentType) =>
        contentType is not null && MediaTypeHeaderValue.TryParse(contentType, out var parsed) && parsed.MediaType is { } type
        && type.IndexOf('/', StringComparison.Ordinal) is var slash && slash > 0 && slash < type.Length - 1;
}
