using System.Buffers;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Templates;

/// <summary>
/// The static attachment files of the templates, for example terms of use (D613). A static file is in the folder
/// <c>Attachments</c> of a template folder, with the file name <c>{language}.{name}</c>. It is a template of the reserved
/// message type <see cref="Type"/>: its part is its name, and its kind is <see cref="TemplatePartKind.File"/>. So the
/// template selector finds a file with the fallback of D123. A registration of a template engine for a message type with
/// the name <c>Attachments</c> fails at startup.
/// </summary>
public static class TemplateAttachments
{
    private static readonly SearchValues<char> _stemCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789-_");
    private static readonly SearchValues<char> _extensionCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789");

    /// <summary>Gets the reserved message type <c>Attachments</c> of the static files, which is also the name of their folder.</summary>
    public static MessageType Type { get; } = new("Attachments");

    /// <summary>
    /// Gets whether a name is the name of a static file: small ASCII letters, digits, <c>-</c>, and <c>_</c>, and one
    /// <c>.</c> before an extension of small ASCII letters and digits, for example <c>terms-2030.pdf</c>. A capital letter is
    /// not valid, because Windows ignores the case of a file name and Linux does not.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>True for a valid name.</returns>
    public static bool IsValidName(string? name)
    {
        var dot = name?.IndexOf('.', StringComparison.Ordinal) ?? -1;
        return dot > 0
            && dot < name!.Length - 1
            && !name.AsSpan(0, dot).ContainsAnyExcept(_stemCharacters)
            && !name.AsSpan(dot + 1).ContainsAnyExcept(_extensionCharacters);
    }
}
