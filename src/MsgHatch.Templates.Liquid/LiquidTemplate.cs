using System.Diagnostics;
using System.Globalization;
using System.Reflection;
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
    private static readonly Assembly _fluid = typeof(FluidParser).Assembly;

    public TemplateLookup Lookup => lookup;

    public async ValueTask<FailureOr<string>> RenderAsync(TPayload payload, CultureInfo culture, CancellationToken ct)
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
            return LiquidPartials.StoreErrorOf(context) ?? new Failure(FailureTypes.TemplateInvalid, TextOf(exception));
        }
    }

    /// <summary>
    /// An unknown name (D207), an unknown filter (D211), the step limit (D210), a partial that is missing, that does not
    /// parse, or that renders itself too deep (D364), and an exception of the .NET runtime in a filter of Fluid, for
    /// example a division by 0 (D385), are template errors. An exception that the payload code or a template store
    /// throws is not, also when the .NET runtime throws it for them, so it reaches the caller. Nor is a cancellation.
    /// </summary>
    private static bool IsTemplateError(Exception exception) =>
        exception is FluidException || (exception is not OperationCanceledException && FirstCodeOf(exception) == _fluid);

    /// <summary>The assembly of the first frame of the stack that is not of the .NET runtime, or null for a frame with no method.</summary>
    private static Assembly? FirstCodeOf(Exception exception) =>
        new StackTrace(exception).GetFrames()
            .Select(static frame => frame.GetMethod()?.DeclaringType?.Assembly)
            .FirstOrDefault(static assembly => assembly?.GetName().Name?.StartsWith("System.", StringComparison.Ordinal) != true);

    /// <summary>The text of a Fluid exception, or the type of an exception of the .NET runtime, whose text can hold a payload value (D397).</summary>
    private static string TextOf(Exception exception) =>
        exception is FluidException || exception.TargetSite?.DeclaringType?.Assembly == _fluid
            ? exception.Message
            : $"Each filter of the template must give a value for its input. A filter threw {exception.GetType().Name}.";
}
