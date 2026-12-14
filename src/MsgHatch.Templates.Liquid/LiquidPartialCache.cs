using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Fluid;

namespace MsgHatch.Templates.Liquid;

/// <summary>
/// The parsed partials of one set of Fluid options (D482, D491). Fluid keeps each parsed partial here under the cache key
/// of <see cref="LiquidPartials"/>, which has the number of the parse cache of the store. The cache holds about
/// <c>MaxEntries</c> of <see cref="TemplateCacheOptions"/> entries, and parallel adds can exceed the limit by a few entries
/// (D500).
/// </summary>
/// <param name="maxEntries">The limit of the entries.</param>
internal sealed class LiquidPartialCache(int maxEntries) : ITemplateCache
{
    // Count takes each lock, and the default constructor adds locks at each resize up to 1,024, which Clear keeps.
    private readonly ConcurrentDictionary<string, (DateTimeOffset LastModified, IFluidTemplate Template)> _templates = new(Environment.ProcessorCount, 31, StringComparer.Ordinal);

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

    // ponytail: a clear at about MaxEntries with no lock, an eviction of the oldest entry if the hosts use more parsed partials
    public void SetTemplate(string path, DateTimeOffset lastModified, IFluidTemplate template)
    {
        if (_templates.Count >= maxEntries && !_templates.ContainsKey(path))
        {
            _templates.Clear();
        }

        _templates[path] = (lastModified, template);
    }
}
