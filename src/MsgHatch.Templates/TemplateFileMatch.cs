namespace MsgHatch.Templates;

/// <summary>One static file that <see cref="TemplateSelector"/> found, with the lookup that found it (D123, D613).</summary>
/// <param name="File">The bytes and the key of the file.</param>
/// <param name="Lookup">The lookup that found it: the language and the template scope after the fallback.</param>
/// <param name="FromTenantStore">True when the template store of the tenant gave the file, and false for the shared template store.</param>
public readonly record struct TemplateFileMatch(TemplateFile File, TemplateLookup Lookup, bool FromTenantStore);
