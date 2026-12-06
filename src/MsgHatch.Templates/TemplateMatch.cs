namespace MsgHatch.Templates;

/// <summary>One template that <see cref="TemplateSelector"/> found, with the lookup that found it (D123, D214).</summary>
/// <param name="Source">The text and the key of the template.</param>
/// <param name="Lookup">The lookup that found it: the language and the template scope after the fallback.</param>
public readonly record struct TemplateMatch(TemplateSource Source, TemplateLookup Lookup)
{
    /// <summary>
    /// Gets the template store that gave the source, which <see cref="TemplateSelector"/> sets, or null for a match of
    /// host code. The engines keep the parsed templates of each store apart, because two stores can give the same
    /// <see cref="TemplateKey"/> with other texts. A match with no store gets no parse cache (D491).
    /// </summary>
    public ITemplateStore? Store { get; init; }
}
