using System.Buffers;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;

namespace MsgHatch.Domain.Telemetry;

/// <summary>
/// The logger scope of the trace id of the earlier stage (D454): the one pair <c>LinkedTraceId</c> with the trace id of
/// the stored trace context of a message, as 32 lowercase hexadecimal characters. A provider writes the pair only when it
/// writes scopes. The scope makes the text one time, at the first read of a provider, so a host with no provider that
/// reads scopes gets no text.
/// </summary>
// ponytail: one scope for each message, a property of each log method if the bytes of the scope count in a host
internal sealed class LinkedTraceScope : IReadOnlyList<KeyValuePair<string, object?>>
{
    private const string _key = "LinkedTraceId";
    private const int _traceIdStart = 3;
    private const int _traceIdLength = 32;
    private static readonly SearchValues<char> _lowerHex = SearchValues.Create("0123456789abcdef");

    private readonly string _traceParent;
    private string? _traceId;

    private LinkedTraceScope(string traceParent)
    {
        _traceParent = traceParent;
    }

    public int Count => 1;

    private string TraceId => _traceId ??= _traceParent.Substring(_traceIdStart, _traceIdLength);

    public KeyValuePair<string, object?> this[int index] => index == 0
        ? new KeyValuePair<string, object?>(_key, TraceId)
        : throw new ArgumentOutOfRangeException(nameof(index), index, $"index must be 0, because the scope has 1 pair. It is {index}.");

    /// <summary>
    /// Begins the scope for the stored trace context of a message. It gives null and allocates nothing for no context, or
    /// for a text that <see cref="System.Diagnostics.ActivityContext.TryParse(string?, string?, out System.Diagnostics.ActivityContext)"/>
    /// refuses.
    /// </summary>
    public static IDisposable? Begin(ILogger logger, string? traceParent) =>
        IsAcceptedByTryParse(traceParent) ? logger.BeginScope(new LinkedTraceScope(traceParent)) : null;

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
    {
        yield return this[0];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override string ToString() => $"{_key}:{TraceId}";

    /// <summary>
    /// The rule of <c>ActivityContext.TryParse</c>, which allocates the text of each id: 55 characters, a version of 2
    /// lowercase hexadecimal characters that is not <c>ff</c>, a trace id and a span id of lowercase hexadecimal characters
    /// that are not all <c>0</c>, and flags of 2 lowercase hexadecimal characters.
    /// </summary>
    private static bool IsAcceptedByTryParse([NotNullWhen(true)] string? text) =>
        text is { Length: 55 }
        && IsLowerHex(text.AsSpan(0, 2)) && !text.AsSpan(0, 2).SequenceEqual("ff")
        && IsLowerHexNotAllZeros(text.AsSpan(_traceIdStart, _traceIdLength))
        && IsLowerHexNotAllZeros(text.AsSpan(36, 16))
        && IsLowerHex(text.AsSpan(53, 2));

    private static bool IsLowerHex(ReadOnlySpan<char> text) => !text.ContainsAnyExcept(_lowerHex);

    private static bool IsLowerHexNotAllZeros(ReadOnlySpan<char> text) => IsLowerHex(text) && text.ContainsAnyExcept('0');
}
