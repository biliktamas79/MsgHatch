using System.Buffers;
using System.Diagnostics.CodeAnalysis;

namespace MsgHatch.Domain.Identity;

internal static class IdentityNames
{
    public const int MaxLength = 127;

    public const string Rule = "A name has at most 127 characters, contains only ASCII letters, digits, and '_', and starts with a letter.";

    private static readonly SearchValues<char> _nameCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_");

    public static string Validate(string name, string paramName)
    {
        ArgumentNullException.ThrowIfNull(name, paramName);
        return IsValid(name)
            ? name
            : throw new ArgumentException(Rule, paramName);
    }

    public static bool IsValid([NotNullWhen(true)] string? name) =>
        name is { Length: > 0 and <= MaxLength } && char.IsAsciiLetter(name[0]) && !name.AsSpan().ContainsAnyExcept(_nameCharacters);
}
