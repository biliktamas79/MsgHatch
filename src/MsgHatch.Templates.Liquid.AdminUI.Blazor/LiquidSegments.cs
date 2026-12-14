using MsgHatch.Templates.AdminUI.Blazor;

namespace MsgHatch.Templates.Liquid.AdminUI.Blazor;

/// <summary>
/// The segments of a Liquid text: the Liquid spans, and in an html part the HTML spans of each text span. The text is
/// tokenized one time, and one pass merges the text spans with the HTML spans, because both are in the order of the text
/// (I-5).
/// </summary>
internal static class LiquidSegments
{
    private const char _codeMask = 'x';

    public static List<TextSegment> Of(string text, Dictionary<int, string> marks, bool html)
    {
        var liquidSpans = LiquidTokenizer.Tokenize(text);
        var htmlSpans = html ? HtmlTokenizer.Tokenize(MaskLiquidCode(text, liquidSpans)) : [];
        var segments = new List<TextSegment>();
        var firstHtmlSpan = 0;
        foreach (var span in liquidSpans)
        {
            if (html && span.Kind == LiquidSpanKind.Text)
            {
                firstHtmlSpan = AddHtmlPieces(segments, htmlSpans, firstHtmlSpan, span.Start, span.Start + span.Length, marks);
            }
            else
            {
                AddWithMarks(segments, new TextSegment(span.Start, span.Length, CssClassOf(span.Kind)), marks);
            }
        }

        return segments;
    }

    private static string CssClassOf(LiquidSpanKind kind) => kind switch
    {
        LiquidSpanKind.Delimiter => "liquid-delimiter",
        LiquidSpanKind.TagName => "liquid-tagname",
        LiquidSpanKind.FilterName => "liquid-filtername",
        LiquidSpanKind.Quoted => "liquid-quoted",
        LiquidSpanKind.Number => "liquid-number",
        LiquidSpanKind.Code => "liquid-code",
        LiquidSpanKind.Comment => "liquid-comment",
        LiquidSpanKind.Raw => "liquid-raw",
        _ => "liquid-text",
    };

    private static string MaskLiquidCode(string text, IReadOnlyList<LiquidSpan> liquidSpans)
    {
        var masked = text.ToCharArray();
        foreach (var span in liquidSpans)
        {
            if (span.Kind != LiquidSpanKind.Text)
            {
                masked.AsSpan(span.Start, span.Length).Fill(_codeMask);
            }
        }

        return new string(masked);
    }

    /// <summary>
    /// Adds the pieces of the HTML spans inside one text span, from the first HTML span that can reach it. It gives the
    /// first HTML span that can reach the next text span: an HTML span that ends after this text span can also cover the
    /// next one.
    /// </summary>
    private static int AddHtmlPieces(
        List<TextSegment> segments, IReadOnlyList<HtmlSpan> htmlSpans, int first, int start, int end, Dictionary<int, string> marks)
    {
        while (first < htmlSpans.Count && htmlSpans[first].Start + htmlSpans[first].Length <= start)
        {
            first++;
        }

        for (var index = first; index < htmlSpans.Count && htmlSpans[index].Start < end; index++)
        {
            var span = htmlSpans[index];
            var pieceStart = Math.Max(start, span.Start);
            var pieceEnd = Math.Min(end, span.Start + span.Length);
            if (pieceEnd > pieceStart)
            {
                AddWithMarks(segments, new TextSegment(pieceStart, pieceEnd - pieceStart, HtmlTokenizer.CssClassOf(span.Kind)), marks);
            }
        }

        return first;
    }

    private static void AddWithMarks(List<TextSegment> segments, TextSegment piece, Dictionary<int, string> marks)
    {
        var start = piece.Start;
        var end = piece.Start + piece.Length;
        if (!HasMarkIn(marks, start, end))
        {
            segments.Add(piece);
            return;
        }

        for (var offset = start; offset < end; offset++)
        {
            if (marks.TryGetValue(offset, out var mark))
            {
                AddUnmarked(segments, piece.CssClass, start, offset);
                segments.Add(new TextSegment(offset, 1, piece.CssClass, mark));
                start = offset + 1;
            }
        }

        AddUnmarked(segments, piece.CssClass, start, end);
    }

    /// <summary>True when a mark is inside the piece. A text has few marks, so the check walks the marks and not the characters (UI-6).</summary>
    private static bool HasMarkIn(Dictionary<int, string> marks, int start, int end)
    {
        foreach (var offset in marks.Keys)
        {
            if (offset >= start && offset < end)
            {
                return true;
            }
        }

        return false;
    }

    private static void AddUnmarked(List<TextSegment> segments, string cssClass, int start, int end)
    {
        if (end > start)
        {
            segments.Add(new TextSegment(start, end - start, cssClass));
        }
    }
}
