using System.Globalization;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates.Placeholders;
using MsgHatch.Templates;

namespace MsgHatch.Templates.Placeholders;

/// <summary>
/// The placeholder engine (D45, section 4.10). It selects the template of one part with the fallback of D123, parses
/// and binds it one time for each <see cref="TemplateKey"/>, and replaces each <c>{{PropertyName}}</c> with a payload
/// property. A render completes synchronously. A lookup that hits the cache of the prepared templates allocates nothing
/// (section 4.11).
/// </summary>
/// <typeparam name="TPayload">The payload type, with the placeholder writer of the source generator.</typeparam>
public sealed class PlaceholderTemplateEngine<TPayload> : ITemplateEngine<TPayload>
    where TPayload : IPlaceholderPayload<TPayload>
{
    private readonly TemplateSelector _selector;
    private readonly int _maxEntries;

    /// <summary>Makes the engine of one tenant key.</summary>
    /// <param name="tenantStore">The template store of the tenant, or null for no tenant or no tenant template store.</param>
    /// <param name="sharedStore">The shared template store, or null when none is registered.</param>
    /// <param name="options">The options, with the default language of the fallback.</param>
    /// <param name="cacheOptions">The options of the parse cache of each template store (D500).</param>
    public PlaceholderTemplateEngine(
        ITemplateStore? tenantStore, ITemplateStore? sharedStore, IOptions<MsgHatchOptions> options, IOptions<TemplateCacheOptions> cacheOptions)
        : this(new TemplateSelector(tenantStore, sharedStore, (options ?? throw new ArgumentNullException(nameof(options))).Value.DefaultLanguage), cacheOptions)
    {
    }

    /// <summary>Makes the engine of one tenant key with a template selector.</summary>
    /// <param name="selector">The template selector of the tenant key.</param>
    /// <param name="cacheOptions">The options of the parse cache of each template store (D500).</param>
    public PlaceholderTemplateEngine(TemplateSelector selector, IOptions<TemplateCacheOptions> cacheOptions)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(cacheOptions);
        _selector = selector;
        _maxEntries = cacheOptions.Value.MaxEntries;
    }

    /// <inheritdoc/>
    public async ValueTask<FailureOr<ITemplate<TPayload>>> PrepareAsync(TemplateRequest request, CancellationToken ct)
    {
        var source = await _selector.FindAsync(request, ct);
        if (source.IsFailure)
        {
            return source.Failure;
        }

        var template = ParsedTemplateCache<TPayload>.GetOrParse(source.Value, _maxEntries);
        return template.IsFailure ? template.Failure : FailureOr<ITemplate<TPayload>>.ForValue(template.Value);
    }

    /// <inheritdoc/>
    public ValueTask<FailureOr<IReadOnlyList<TemplateIssue>>> CheckAsync(TemplateLookup lookup, string text, CancellationToken ct)
    {
        IReadOnlyList<TemplateIssue> issues = TemplateParser.Parse(DraftOf(lookup, text), lookup.Kind, TPayload.Writer).Failure is { } error
            ? [new TemplateIssue(error.Message ?? error.Type.Name, Line: null, Column: null)]
            : [];
        return ValueTask.FromResult(FailureOr<IReadOnlyList<TemplateIssue>>.ForValue(issues));
    }

    /// <inheritdoc/>
    public ValueTask<FailureOr<string>> RenderAsync(TemplateLookup lookup, string text, TPayload payload, CancellationToken ct)
    {
        var parsed = TemplateParser.Parse(DraftOf(lookup, text), lookup.Kind, TPayload.Writer);
        return parsed.IsFailure
            ? ValueTask.FromResult<FailureOr<string>>(parsed.Failure)
            : new PlaceholderTemplate<TPayload>(parsed.Value, lookup).RenderAsync(payload, CultureInfo.GetCultureInfo(lookup.Language), ct);
    }

    private static TemplateSource DraftOf(TemplateLookup lookup, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new TemplateSource(new TemplateKey($"{lookup.Type.Name}.{lookup.Language}.{lookup.Part}", 0), text);
    }
}
