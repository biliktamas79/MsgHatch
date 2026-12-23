namespace MsgHatch;

/// <summary>
/// An id in a file or folder name (section 4.5, D172, D201): escaped with <see cref="Uri.EscapeDataString(string)"/>,
/// which also escapes <c>^</c>, each capital letter A to Z as <c>^</c> and the small letter, and each <c>.</c> as
/// <c>%2E</c>. Windows and macOS ignore the case of a name, but an id is case-sensitive. So two ids never give one name.
/// No id names the folder <c>.</c> or <c>..</c>, and Windows cannot remove a final dot. It makes the name in one string
/// (D385). A result that Windows reads as a device, <c>con</c>, <c>prn</c>, <c>aux</c>, <c>nul</c>, <c>com0</c> to
/// <c>com9</c>, or <c>lpt0</c> to <c>lpt9</c>, gets its first letter as the percent escape in the form of the scheme, for
/// example <c>%63on</c> and <c>%6^eul</c> (D481, D493). A result holds no <c>.</c>, and its only capital letter is the
/// <c>E</c> of <c>%2E</c>, so the compare is exact and ordinal, and <c>CON</c>, <c>con.x</c>, or <c>console</c> keeps its
/// name. Each package that names a file or a folder after an id compiles this file.
/// </summary>
internal static class FileNames
{
    public static string Escape(string id)
    {
        var escaped = EscapeEachCharacter(id);
        return IsDeviceName(escaped) ? WithTheFirstLetterEscaped(escaped) : escaped;
    }

    private static bool IsDeviceName(string name) =>
        name is "con" or "prn" or "aux" or "nul"
        || (name.Length == 4 && char.IsAsciiDigit(name[3]) && (name.StartsWith("com", StringComparison.Ordinal) || name.StartsWith("lpt", StringComparison.Ordinal)));

    private static string WithTheFirstLetterEscaped(string name) => name[0] switch
    {
        'c' => "%63",
        'p' => "%70",
        'a' => "%61",
        'n' => "%6^e",
        _ => "%6^c",
    } + name[1..];

    private static string EscapeEachCharacter(string id)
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
