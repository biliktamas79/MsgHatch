using System.Buffers;
using System.Diagnostics.CodeAnalysis;

namespace MsgHatch.Domain.Identity;

internal static class IdentityNames
{
    public const int MaxLength = 127;

    private static readonly SearchValues<char> _nameCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_");

    public static string Validate(string name, string subject, string paramName)
    {
        ArgumentNullException.ThrowIfNull(name, paramName);
        return IsValid(name)
            ? name
            : throw new ArgumentException(RuleBrokenBy(subject, name), paramName);
    }

    public static bool IsValid([NotNullWhen(true)] string? name) =>
        name is { Length: > 0 and <= MaxLength } && char.IsAsciiLetter(name[0]) && !name.AsSpan().ContainsAnyExcept(_nameCharacters);

    public static string RuleBrokenBy(string subject, string? name) =>
        $"{subject} must have 1 to {MaxLength} characters, contain only ASCII letters, digits, and '_', and start with an ASCII letter. {FaultOf(name)}";

    private static string FaultOf(string? name) => name switch
    {
        null => "It is null.",
        "" => "It is empty.",
        { Length: > MaxLength } => $"It has {name.Length} characters.",
        _ when !char.IsAsciiLetter(name[0]) => "Its first character is not an ASCII letter.",
        _ => $"The character at index {name.AsSpan().IndexOfAnyExcept(_nameCharacters)} is not an ASCII letter, a digit, or '_'.",
    };
}
