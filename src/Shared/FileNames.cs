namespace MsgHatch;

/// <summary>
/// An id in a file or folder name (section 4.5, D172, D201): escaped with <see cref="Uri.EscapeDataString(string)"/>,
/// which also escapes <c>^</c>, each capital letter A to Z as <c>^</c> and the small letter, and each <c>.</c> as
/// <c>%2E</c>. Windows and macOS ignore the case of a name, but an id is case-sensitive. So two ids never give one name.
/// No id names the folder <c>.</c> or <c>..</c>, and Windows cannot remove a final dot. It makes the name in one string
/// (D385). Each package that names a file or a folder after an id compiles this file.
/// </summary>
internal static class FileNames
{
    public static string Escape(string id)
    {
        var escaped = Uri.EscapeDataString(id);
        var length = escaped.Length;
        foreach (var character in escaped)
        {
            length += character == '.' ? 2 : char.IsAsciiLetterUpper(character) ? 1 : 0;
        }

        return length == escaped.Length ? escaped : string.Create(length, escaped, static (name, source) =>
        {
            var index = 0;
            foreach (var character in source)
            {
                if (character == '.')
                {
                    "%2E".CopyTo(name[index..]);
                    index += 3;
                }
                else if (char.IsAsciiLetterUpper(character))
                {
                    name[index++] = '^';
                    name[index++] = char.ToLowerInvariant(character);
                }
                else
                {
                    name[index++] = character;
                }
            }
        });
    }
}
