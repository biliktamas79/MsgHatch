using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates;
using MsgHatch.Templates.Placeholders;

namespace MsgHatch.Templates.Placeholders;

/// <summary>
/// The prepared templates of one payload type and one template store (section 4.10, D482, D491): each
/// <see cref="TemplateKey"/> of a part kind is parsed and bound one time, and its prepared template is kept, so that a
/// cache hit allocates nothing (section 4.11). Each store has its own instance, which lives as long as the store, so two
/// stores with the same key and other texts give two templates. An instance holds about <c>MaxEntries</c> of
/// <see cref="TemplateCacheOptions"/> entries, which the first engine that uses the store gives (D500). Parallel adds can
/// exceed the limit by a few entries. A match with no store gets no cache. An invalid template is parsed again on each
/// lookup, so that its error stays visible.
/// </summary>
/// <typeparam name="TPayload">The payload type.</typeparam>
/// <param name="maxEntries">The limit of the entries.</param>
internal sealed class ParsedTemplateCache<TPayload>(int maxEntries)
    where TPayload : IPlaceholderPayload<TPayload>
{
    private static readonly ConditionalWeakTable<ITemplateStore, ParsedTemplateCache<TPayload>> _caches = new();

    // Count takes each lock, and the default constructor adds locks at each resize up to 1,024, which Clear keeps.
    private readonly ConcurrentDictionary<(TemplateKey Key, TemplatePartKind Kind), PlaceholderTemplate<TPayload>> _templates = new(Environment.ProcessorCount, 31);

    public static FailureOr<PlaceholderTemplate<TPayload>> GetOrParse(TemplateMatch match, int maxEntries) =>
        match.Store is { } store ? CacheOf(store, maxEntries).GetOrParseOfTheStore(match) : Parse(match);

    private static ParsedTemplateCache<TPayload> CacheOf(ITemplateStore store, int maxEntries) =>
        _caches.TryGetValue(store, out var cache) ? cache : NewCacheOf(store, maxEntries);

    private static ParsedTemplateCache<TPayload> NewCacheOf(ITemplateStore store, int maxEntries) =>
        _caches.GetValue(store, _ => new ParsedTemplateCache<TPayload>(maxEntries));

    private static FailureOr<PlaceholderTemplate<TPayload>> Parse(TemplateMatch match)
    {
        var (source, lookup) = match;
        var parsed = TemplateParser.Parse(source, lookup.Kind, TPayload.Writer);
        return parsed.IsFailure ? parsed.Failure : new PlaceholderTemplate<TPayload>(parsed.Value, lookup);
    }

    private FailureOr<PlaceholderTemplate<TPayload>> GetOrParseOfTheStore(TemplateMatch match)
    {
        var key = (match.Source.Key, match.Lookup.Kind);
        if (_templates.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var parsed = Parse(match);
        return parsed.IsFailure ? parsed.Failure : Add(key, parsed.Value);
    }

    // ponytail: a clear at about MaxEntries with no lock, an eviction of the oldest entry if a store has more parsed templates in use
    private PlaceholderTemplate<TPayload> Add((TemplateKey Key, TemplatePartKind Kind) key, PlaceholderTemplate<TPayload> template)
    {
        if (_templates.Count >= maxEntries)
        {
            _templates.Clear();
        }

        return _templates.GetOrAdd(key, template);
    }
}
