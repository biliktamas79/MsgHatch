using System.ComponentModel.DataAnnotations;

namespace MsgHatch.Templates;

/// <summary>
/// The settings of the parse caches of the template engines (D500): the parsed templates of one template store for each
/// engine, and the parsed partials of one set of options of the Liquid engine. A cache reads the value one time, so a change
/// of the configuration needs a restart of the host.
/// </summary>
public sealed class TemplateCacheOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:TemplateCache</c>, by default
    /// <c>MsgHatch:TemplateCache</c>.
    /// </summary>
    public const string SectionKey = "TemplateCache";

    /// <summary>
    /// The limit of the entries of each parse cache. A new entry at the limit clears the cache first. The limit is not exact:
    /// parallel adds can exceed it by a few entries, so a cache holds about this count.
    /// </summary>
    [Range(1, 1_000_000)]
    public int MaxEntries { get; set; } = 1_024;
}
