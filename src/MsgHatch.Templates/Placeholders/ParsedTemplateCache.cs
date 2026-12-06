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
/// stores with the same key and other texts give two templates. An instance holds at most 1,024 entries. A match with no
/// store gets no cache. An invalid template is parsed again on each lookup, so that its error stays visible.
/// </summary>
/// <typeparam name="TPayload">The payload type.</typeparam>
internal sealed class ParsedTemplateCache<TPayload>
    where TPayload : IPlaceholderPayload<TPayload>
{
    private const int _maxEntries = 1_024;

    private static readonly ConditionalWeakTable<ITemplateStore, ParsedTemplateCache<TPayload>> _caches = new();

    private readonly ConcurrentDictionary<(TemplateKey Key, TemplatePartKind Kind), PlaceholderTemplate<TPayload>> _templates = new();

    public static ErrorOr<PlaceholderTemplate<TPayload>> GetOrParse(TemplateMatch match) =>
        match.Store is { } store ? _caches.GetValue(store, static _ => new()).GetOrParseOfTheStore(match) : Parse(match);

    private static ErrorOr<PlaceholderTemplate<TPayload>> Parse(TemplateMatch match)
    {
        var (source, lookup) = match;
        var parsed = TemplateParser.Parse(source, lookup.Kind, TPayload.Writer);
        return parsed.IsError ? parsed.Error : new PlaceholderTemplate<TPayload>(parsed.Value, lookup);
    }

    private ErrorOr<PlaceholderTemplate<TPayload>> GetOrParseOfTheStore(TemplateMatch match)
    {
        var key = (match.Source.Key, match.Lookup.Kind);
        if (_templates.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var parsed = Parse(match);
        return parsed.IsError ? parsed.Error : Add(key, parsed.Value);
    }

    // ponytail: a clear at the limit, an eviction of the oldest entry if a store has more than 1,024 parsed templates in use
    private PlaceholderTemplate<TPayload> Add((TemplateKey Key, TemplatePartKind Kind) key, PlaceholderTemplate<TPayload> template)
    {
        if (_templates.Count >= _maxEntries)
        {
            _templates.Clear();
        }

        return _templates.GetOrAdd(key, template);
    }
}
