using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace MsgHatch.SourceGeneration;

/// <summary>
/// A diagnostic of a generator as plain values: its rule, the file, the span, and the lines of its location, and the
/// texts of its message. A model of the pipeline that holds a <see cref="Diagnostic"/> or a <see cref="Location"/> keeps
/// the syntax tree, and the next run cannot find it equal, so the cache of the pipeline does not work in an error state
/// (G-14 of D385).
/// </summary>
internal sealed record EquatableDiagnostic(DiagnosticDescriptor Rule, string FilePath, TextSpan Span, LinePositionSpan Lines, string[] Texts)
{
    public static EquatableDiagnostic Of(DiagnosticDescriptor rule, Location location, params string[] texts) =>
        new(rule, location.SourceTree?.FilePath ?? string.Empty, location.SourceSpan, location.GetLineSpan().Span, texts);

    public Diagnostic ToDiagnostic() => Diagnostic.Create(Rule, Location.Create(FilePath, Span, Lines), Texts);

    public bool Equals(EquatableDiagnostic? other) =>
        other is not null && Rule.Equals(other.Rule) && FilePath == other.FilePath && Span == other.Span && Lines == other.Lines
        && Texts.SequenceEqual(other.Texts);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Rule.Id) ^ Span.GetHashCode();
}
