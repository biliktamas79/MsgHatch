using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Fluid;

namespace MsgHatch.Templates.Liquid;

/// <summary>
/// The parsed partials of one set of Fluid options (D482, D491). Fluid keeps each parsed partial here under the cache key
/// of <see cref="LiquidPartials"/>, which has the number of the parse cache of the store. The cache holds at most 1,024
/// entries.
/// </summary>
internal sealed class LiquidPartialCache : ITemplateCache
{
    private const int _maxEntries = 1_024;

    private readonly ConcurrentDictionary<string, (DateTimeOffset LastModified, IFluidTemplate Template)> _templates = new(StringComparer.Ordinal);

    public bool TryGetTemplate(string path, DateTimeOffset lastModified, [MaybeNullWhen(false)] out IFluidTemplate template)
    {
        if (_templates.TryGetValue(path, out var entry) && entry.LastModified == lastModified)
        {
            template = entry.Template;
            return true;
        }

        template = null;
        return false;
    }

    // ponytail: a clear at the limit, an eviction of the oldest entry if the hosts use more than 1,024 parsed partials
    public void SetTemplate(string path, DateTimeOffset lastModified, IFluidTemplate template)
    {
        if (_templates.Count >= _maxEntries && !_templates.ContainsKey(path))
        {
            _templates.Clear();
        }

        _templates[path] = (lastModified, template);
    }
}
