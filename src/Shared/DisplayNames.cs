using System.Buffers;

namespace MsgHatch;

/// <summary>
/// The display name of a sender in the text <c>Name &lt;address&gt;</c> (D385, D389). A name with one of the characters
/// <c>,;&lt;&gt;()[]:</c>, a double quote, or a backslash is in double quotes, because a provider reads an unquoted comma as
/// the end of an address. The email channel, the SES client, and the Resend client compile this file.
/// </summary>
internal static class DisplayNames
{
    private static readonly SearchValues<char> _special = SearchValues.Create(",;<>()[]:\"\\");

    public static string QuotedIfSpecial(string name) => name.AsSpan().ContainsAny(_special) ? Quoted(name) : name;

    public static string Quoted(string name) =>
        $"\"{name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
}
