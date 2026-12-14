using System.Globalization;
using Fluid;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates;

namespace MsgHatch.Templates.Liquid;

/// <summary>
/// The Liquid engine (D203, D216, section 4.10). It selects the template of one part with the fallback of D123 and the
/// company folders of D199, and parses it one time for each <see cref="TemplateKey"/> (D210). A render reads the partials
/// with the same selector, in the language of the found body (D577) and the template scope of the request, also the render of a draft (D363).
/// </summary>
/// <typeparam name="TPayload">The payload type, the model of the template (D209).</typeparam>
/// <param name="selector">The template selector of the tenant key.</param>
/// <param name="time">The clock of the value <c>now</c>.</param>
/// <param name="options">The Fluid options of the payload type, with its member types (D385).</param>
/// <param name="maxEntries">The limit of the entries of the parse cache of each template store (D500).</param>
internal sealed class LiquidTemplateEngine<TPayload>(TemplateSelector selector, TimeProvider time, TemplateOptions options, int maxEntries)
    : ITemplateEngine<TPayload>
{
    public async ValueTask<FailureOr<ITemplate<TPayload>>> PrepareAsync(TemplateRequest request, CancellationToken ct)
    {
        var source = await selector.FindAsync(request, ct);
        if (source.IsFailure)
        {
            return source.Failure;
        }

        var template = LiquidTemplateCache.GetOrParse(source.Value, maxEntries);
        return template.IsFailure
            ? template.Failure
            : FailureOr<ITemplate<TPayload>>.ForValue(new LiquidTemplate<TPayload>(
                template.Value, source.Value.Lookup, time, new LiquidPartials(selector, source.Value.Lookup.Language, request.Scope, request.Kind, maxEntries), options));
    }

    public ValueTask<FailureOr<IReadOnlyList<TemplateIssue>>> CheckAsync(TemplateLookup lookup, string text, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<TemplateIssue>>.ForValue(LiquidTemplateCheck.Check(lookup, text, options.Filters)));

    public async ValueTask<FailureOr<string>> RenderAsync(TemplateLookup lookup, string text, TPayload payload, CancellationToken ct)
    {
        var template = LiquidTemplateCache.Parse(LiquidTemplateCheck.DraftOf(lookup, text));
        return template.IsFailure
            ? template.Failure
            : await new LiquidTemplate<TPayload>(
                    template.Value, lookup, time, new LiquidPartials(selector, lookup.Language, lookup.Scope, lookup.Kind, maxEntries), options)
                .RenderAsync(payload, CultureInfo.GetCultureInfo(lookup.Language), ct);
    }
}
