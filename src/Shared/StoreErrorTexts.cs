using System.Globalization;
using System.Text.Json;

namespace MsgHatch;

/// <summary>
/// The text of an error that a store makes from an exception (D490): the name of the exception type, and then the code of
/// the provider in parentheses, for example <c>SqlException (1205)</c>. An exception with no code gives only the name. The
/// text never holds the text of the exception, because the text of a provider can hold the value of a key or a full file
/// path. The error keeps the exception, so the log has the full text. A <see cref="JsonException"/> of a stored value gives
/// the name and its position, because System.Text.Json quotes the token that it cannot read (D498). The position is only
/// in the text when the exception comes from a read of the stored bytes themselves. A read of a parsed part marks its
/// exception, and the text is then only the name, because that position counts from the start of the part (D529). Each
/// store package that makes an error from an exception compiles this file, and <c>MsgHatch.Domain</c> and
/// <c>MsgHatch.Subscriptions</c> compile it for their JSON errors.
/// </summary>
internal static class StoreErrorTexts
{
    private const string _ofAParsedPart = "MsgHatch.Json.OfAParsedPart";
    /// <summary>The name of the exception type, for an exception with no code.</summary>
    public static string Of(Exception exception) => exception.GetType().Name;

    /// <summary>The name of the exception type, and the code in parentheses. A null or empty code gives only the name.</summary>
    public static string Of(Exception exception, string? code) =>
        string.IsNullOrEmpty(code) ? exception.GetType().Name : $"{exception.GetType().Name} ({code})";

    /// <summary>The name of the exception type, and the number in the invariant culture in parentheses. A null number gives only the name.</summary>
    public static string Of(Exception exception, int? code) => Of(exception, code?.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// The name of the exception type, and then the position of the JSON error in the invariant culture, for example
    /// <c>JsonReaderException (line 0, byte 14)</c>. An exception with no line or no byte gives only the name (D498), and so
    /// does an exception of a read of a parsed part (D529).
    /// </summary>
    public static string OfJson(JsonException exception) =>
        !IsOfAParsedPart(exception) && exception is { LineNumber: { } line, BytePositionInLine: { } position }
            ? string.Create(CultureInfo.InvariantCulture, $"{exception.GetType().Name} (line {line}, byte {position})")
            : exception.GetType().Name;

    /// <summary>
    /// Marks the exception of a read of a parsed part of a stored value, for example the event of a message or the object of
    /// a file after the read of its version. Its position is no position in the stored value (D529).
    /// </summary>
    public static void MarkAsOfAParsedPart(JsonException exception) => exception.Data[_ofAParsedPart] = true;

    private static bool IsOfAParsedPart(JsonException exception) => exception.Data.Contains(_ofAParsedPart);

    /// <summary>The name of the exception type, and its <see cref="Exception.HResult"/> as <c>0x</c> and 8 hexadecimal digits in parentheses.</summary>
    public static string WithHResult(Exception exception) =>
        Of(exception, "0x" + exception.HResult.ToString("X8", CultureInfo.InvariantCulture));
}
