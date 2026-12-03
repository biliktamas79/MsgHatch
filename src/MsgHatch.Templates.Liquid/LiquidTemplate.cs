using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Fluid;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates;

namespace MsgHatch.Templates.Liquid;

/// <summary>
/// One prepared template of the Liquid engine: one part (D210). A render has the payload as its model (D209), the
/// culture of the route, the time zone UTC, the <c>now</c> of the <see cref="TimeProvider"/>, its own limit of steps,
/// and the limit of its output (D361) of the options of its engine, which count the partials too (D364). An
/// <see cref="TemplatePartKind.Html"/> part encodes each value, and a plain text part encodes nothing.
/// </summary>
/// <typeparam name="TPayload">The payload type.</typeparam>
/// <param name="template">The parsed text.</param>
/// <param name="lookup">The lookup that found the text, with the kind of the part.</param>
/// <param name="time">The clock of the value <c>now</c>.</param>
/// <param name="partials">The partials of the request.</param>
/// <param name="options">The Fluid options of the payload type.</param>
internal sealed class LiquidTemplate<TPayload>(
    IFluidTemplate template, TemplateLookup lookup, TimeProvider time, LiquidPartials partials, TemplateOptions options)
    : ITemplate<TPayload>
{
    private static readonly HtmlEncoder _html = HtmlEncoder.Create(UnicodeRanges.All);

    public TemplateLookup Lookup => lookup;

    public async ValueTask<ErrorOr<string>> RenderAsync(TPayload payload, CultureInfo culture, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var context = new TemplateContext(payload, options)
        {
            CultureInfo = culture,
            Now = time.GetUtcNow,
            CancellationToken = ct,
        };
        partials.AddTo(context);
        try
        {
            return await template.RenderAsync(context, lookup.Kind == TemplatePartKind.Html ? _html : NullEncoder.Default);
        }
        catch (Exception exception) when (IsTemplateError(exception))
        {
            return LiquidPartials.StoreErrorOf(context) ?? new Error(Errors.TemplateInvalid, exception.Message);
        }
    }

    /// <summary>
    /// An unknown name (D207), an unknown filter (D211), the step limit (D210), and a partial that is missing, that does
    /// not parse, or that renders itself too deep (D364) are template errors. An exception that the payload code throws
    /// is not, so it reaches the caller.
    /// </summary>
    private static bool IsTemplateError(Exception exception) =>
        exception is FluidException || exception.TargetSite?.DeclaringType?.Assembly == typeof(FluidParser).Assembly;
}
