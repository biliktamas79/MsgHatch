using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Fluid;
using Fluid.Ast;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates;

namespace MsgHatch.Templates.Liquid;

/// <summary>
/// The parsed Liquid templates (D210). Each <see cref="TemplateKey"/> is parsed one time for the life of the process.
/// A text with a parse error is parsed again on each lookup, so that its error stays visible. A text with a
/// <c>{% liquid %}</c> tag (D226) or an <c>include</c> tag (D390) is a parse error.
/// </summary>
internal static partial class LiquidTemplateCache
{
    private static readonly FluidParser _parser = new();

    // ponytail: unbounded cache, add a size limit if a store produces many versions
    private static readonly ConcurrentDictionary<TemplateKey, IFluidTemplate> _templates = new();

    public static ErrorOr<IFluidTemplate> GetOrParse(TemplateSource source)
    {
        if (_templates.TryGetValue(source.Key, out var cached))
        {
            return ErrorOr<IFluidTemplate>.ForValue(cached);
        }

        var parsed = Parse(source);
        return parsed.IsError ? parsed : ErrorOr<IFluidTemplate>.ForValue(_templates.GetOrAdd(source.Key, parsed.Value));
    }

    /// <summary>Parses a text with no cache entry, for the check before a write (D219).</summary>
    public static ErrorOr<IFluidTemplate> Parse(TemplateSource source) =>
        LiquidTag().IsMatch(source.Text)
            ? new Error(Errors.TemplateInvalid, $"The template {source.Key.Id} must not have a liquid tag, because the engine refuses each liquid tag.")
            : !_parser.TryParse(source.Text, out var template, out var error)
                ? new Error(Errors.TemplateInvalid, $"The template {source.Key.Id} must be valid Liquid. The parse error of Fluid is: {error}")
                : IncludeTags.AreIn(template)
                    ? new Error(
                        Errors.TemplateInvalid,
                        $"The template {source.Key.Id} must not have an include tag, because the engine reads a partial only with render. Use a render tag in its place.")
                    : ErrorOr<IFluidTemplate>.ForValue(template);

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
