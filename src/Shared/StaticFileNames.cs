using System.Buffers;

namespace MsgHatch;

/// <summary>
/// The rule of the name of a static file of the templates (D613): small ASCII letters, digits, <c>-</c>, and <c>_</c>, and
/// one <c>.</c> before an extension of small ASCII letters and digits. Each package that checks such a name compiles this file.
/// </summary>
internal static class StaticFileNames
{
    private static readonly SearchValues<char> _stemCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789-_");
    private static readonly SearchValues<char> _extensionCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789");

    public static bool IsValid(string? name)
    {
        var dot = name?.IndexOf('.', StringComparison.Ordinal) ?? -1;
        return dot > 0
            && dot < name!.Length - 1
            && !name.AsSpan(0, dot).ContainsAnyExcept(_stemCharacters)
            && !name.AsSpan(dot + 1).ContainsAnyExcept(_extensionCharacters);
    }
}
