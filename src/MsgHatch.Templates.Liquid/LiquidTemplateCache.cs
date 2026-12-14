using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Fluid;
using Fluid.Ast;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates;

namespace MsgHatch.Templates.Liquid;

/// <summary>
/// The parsed Liquid templates of one template store (D210, D482, D491). Each <see cref="TemplateKey"/> is parsed one time
/// for the life of the instance. Each store has its own instance, which lives as long as the store, so two stores with the
/// same key and other texts give two templates. An instance holds about <c>MaxEntries</c> of
/// <see cref="TemplateCacheOptions"/> entries, which the first engine that uses the store gives, and parallel adds can exceed
/// the limit by a few entries (D500). It has a number from a counter of the process that starts at 1, which the cache key of
/// a partial uses. A match with no store gets no cache and the
/// number 0. A text with a parse error is parsed again on each lookup, so that its error stays visible. A text with a
/// <c>{% liquid %}</c> tag (D226) or an <c>include</c> tag (D390) is a parse error.
/// </summary>
internal sealed partial class LiquidTemplateCache
{
    private static readonly FluidParser _parser = new();

    private static readonly ConditionalWeakTable<ITemplateStore, LiquidTemplateCache> _caches = new();

    private static int _lastNumber;

    // Count takes each lock, and the default constructor adds locks at each resize up to 1,024, which Clear keeps.
    private readonly ConcurrentDictionary<TemplateKey, IFluidTemplate> _templates = new(Environment.ProcessorCount, 31);

    private readonly int _maxEntries;

    private LiquidTemplateCache(int maxEntries)
    {
        Number = Interlocked.Increment(ref _lastNumber);
        _maxEntries = maxEntries;
    }

    private int Number { get; }

    public static FailureOr<IFluidTemplate> GetOrParse(TemplateMatch match, int maxEntries) =>
        match.Store is { } store ? Of(store, maxEntries).GetOrParseOfTheStore(match.Source) : Parse(match.Source);

    /// <summary>The number of the instance of the store of a match, or 0 for a match with no store (D491).</summary>
    public static int NumberOf(TemplateMatch match, int maxEntries) => match.Store is { } store ? Of(store, maxEntries).Number : 0;

    /// <summary>Parses a text with no cache entry, for the check before a write (D219).</summary>
    public static FailureOr<IFluidTemplate> Parse(TemplateSource source) =>
        LiquidTag().IsMatch(source.Text)
            ? new Failure(FailureTypes.TemplateInvalid, $"The template {source.Key.Id} must not have a liquid tag, because the engine refuses each liquid tag.")
            : !_parser.TryParse(source.Text, out var template, out var error)
                ? new Failure(FailureTypes.TemplateInvalid, $"The template {source.Key.Id} must be valid Liquid. The parse error of Fluid is: {error}")
                : IncludeTags.AreIn(template)
                    ? new Failure(
                        FailureTypes.TemplateInvalid,
                        $"The template {source.Key.Id} must not have an include tag, because the engine reads a partial only with render. Use a render tag in its place.")
                    : FailureOr<IFluidTemplate>.ForValue(template);

    private static LiquidTemplateCache Of(ITemplateStore store, int maxEntries) =>
        _caches.TryGetValue(store, out var cache) ? cache : NewOf(store, maxEntries);

    private static LiquidTemplateCache NewOf(ITemplateStore store, int maxEntries) =>
        _caches.GetValue(store, _ => new LiquidTemplateCache(maxEntries));

    private FailureOr<IFluidTemplate> GetOrParseOfTheStore(TemplateSource source)
    {
        if (_templates.TryGetValue(source.Key, out var cached))
        {
            return FailureOr<IFluidTemplate>.ForValue(cached);
        }

        var parsed = Parse(source);
        return parsed.IsFailure ? parsed : FailureOr<IFluidTemplate>.ForValue(Add(source.Key, parsed.Value));
    }

    // ponytail: a clear at about MaxEntries with no lock, an eviction of the oldest entry if a store has more parsed templates in use
    private IFluidTemplate Add(TemplateKey key, IFluidTemplate template)
    {
        if (_templates.Count >= _maxEntries)
        {
            _templates.Clear();
        }

        return _templates.GetOrAdd(key, template);
    }

    // Fluid 2.41.1 parsed "a{% liquid %}b" with no error and dropped all text after the tag, also with AllowLiquidTag.
    // Fluid 3.0.1 renders "ab", and gives a parse error for a liquid tag with content. The engine refuses each liquid tag (D362).
    [GeneratedRegex(@"\{%-?\s*liquid\b")]
    private static partial Regex LiquidTag();

    /// <summary>Finds an <c>include</c> tag in a parsed tree, also in a branch that does not run (D390).</summary>
    private sealed class IncludeTags : AstVisitor
    {
        private bool _found;

        public static bool AreIn(IFluidTemplate template)
        {
            var tags = new IncludeTags();
            tags.VisitTemplate(template);
            return tags._found;
        }

        protected override Statement VisitIncludeStatement(IncludeStatement includeStatement)
        {
            _found = true;
            return includeStatement;
        }
    }
}
