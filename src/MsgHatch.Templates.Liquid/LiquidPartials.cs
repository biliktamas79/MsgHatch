using System.Globalization;
using System.Text;
using Fluid;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates;

namespace MsgHatch.Templates.Liquid;

/// <summary>
/// The partials of one prepared template (D363, D364): the template selector of the tenant key, and the language, the
/// template scope, and the kind of the part of the request. The options of each payload type share one file provider,
/// which reads these from the context of the render, so <c>{% render 'layout' %}</c> in an html body reads
/// <c>Partials.{language}.layout.html</c> with the fallback of D123. The cache key of a partial for Fluid is the number of
/// the parse cache of its store and its <see cref="TemplateKey"/>, so Fluid parses each version of each store one time,
/// and two stores never share a parsed partial (D491).
/// </summary>
/// <param name="selector">The template selector of the tenant key.</param>
/// <param name="language">The language where the selector found the body (D577).</param>
/// <param name="scope">The template scope of the request.</param>
/// <param name="kind">The kind of the part that renders the partials.</param>
/// <param name="maxEntries">The limit of the entries of the parse cache of a template store that the number makes (D500).</param>
internal sealed class LiquidPartials(TemplateSelector selector, string language, string? scope, TemplatePartKind kind, int maxEntries)
{
    private const string _partialsKey = "MsgHatch.Partials";
    private const string _storeErrorKey = "MsgHatch.PartialsStoreError";

    /// <summary>Gets the file provider of the options of each payload type.</summary>
    public static ITemplateFileProvider Provider { get; } = new FileProvider();

    /// <summary>Gives a render these partials.</summary>
    public void AddTo(TemplateContext context) => context.AmbientValues[_partialsKey] = this;

    /// <summary>Gets the error of a template store that a partial lookup of the render got, so a render gives it in place of <c>FailureTypes.TemplateInvalid</c>.</summary>
    public static Failure? StoreErrorOf(TemplateContext context) => context.AmbientValues.GetValueOrDefault(_storeErrorKey) as Failure;

    private async ValueTask<TemplateSourceInfo> FindAsync(string name, TemplateContext context, CancellationToken ct)
    {
        if (!TemplatePartials.IsValidName(name))
        {
            throw new FluidException(
                "The name of each partial that the template renders must start with an ASCII letter, and have only ASCII letters, digits, and _. A render tag has another name.");
        }

        var match = await selector.FindAsync(new TemplateRequest(TemplatePartials.Type, language, scope, name, kind), ct);
        if (match.IsFailure)
        {
            KeepStoreError(match.Failure, context);
            throw new FluidException(
                $"The template renders the {kind} partial {name}, but no template store has it in the language {language} or the default language. Save it as a template of the message type {TemplatePartials.Type.Name}.");
        }

        var source = match.Value.Source;
        return new TemplateSourceInfo(
            DateTimeOffset.UnixEpoch,
            _ => ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(source.Text), writable: false)),
            string.Create(CultureInfo.InvariantCulture, $"{LiquidTemplateCache.NumberOf(match.Value, maxEntries)}|{source.Key.Id}|{source.Key.Version}"));
    }

    private static void KeepStoreError(Failure error, TemplateContext context)
    {
        if (error.Type != FailureTypes.NotFound)
        {
            context.AmbientValues[_storeErrorKey] = error;
        }
    }

    private sealed class FileProvider : ITemplateFileProvider
    {
        public async ValueTask<TemplateSourceInfo?> GetFileInfoAsync(string subpath, TemplateContext context, CancellationToken cancellationToken) =>
            await ((LiquidPartials)context.AmbientValues[_partialsKey]).FindAsync(subpath, context, cancellationToken);
    }
}
