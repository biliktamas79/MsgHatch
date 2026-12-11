using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace MsgHatch.Domain.Identity;

internal static class StringIds
{
    public const int MaxLength = 256;

    public static bool IsValid([NotNullWhen(true)] string? value) =>
        value is { Length: > 0 and <= MaxLength } && !ContainsControlCharacterOrUnpairedSurrogate(value);

    public static string Validate(string value, string paramName)
    {
        ArgumentNullException.ThrowIfNull(value, paramName);
        return IsValid(value)
            ? value
            : throw new ArgumentException(RuleBrokenBy("An id", value), paramName);
    }

    public static string RuleBrokenBy(string subject, string? value) =>
        $"{subject} must have 1 to {MaxLength} characters, no control character, and no unpaired surrogate, so that it is valid UTF-16. {FaultOf(value)}";

    private static string FaultOf(string? value) => value switch
    {
        null => "It is null.",
        "" => "It is empty.",
        { Length: > MaxLength } => $"It has {value.Length} characters.",
        _ => "It has a control character or an unpaired surrogate.",
    };

    public static string Format<T>(T id) where T : ISpanFormattable
    {
        Span<char> buffer = stackalloc char[64];
        return id.TryFormat(buffer, out var written, default, CultureInfo.InvariantCulture)
            ? new string(buffer[..written])
            : id.ToString(null, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// True for a control character or a surrogate with no pair (B-7). UTF-8 changes each unpaired surrogate to U+FFFD, so two
    /// different ids would give the same outgoing id.
    /// </summary>
    private static bool ContainsControlCharacterOrUnpairedSurrogate(string value)
    {
        var rest = value.AsSpan();
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out var rune, out var used) != OperationStatus.Done || Rune.IsControl(rune))
            {
                return true;
            }

            rest = rest[used..];
        }

        return false;
    }
}
