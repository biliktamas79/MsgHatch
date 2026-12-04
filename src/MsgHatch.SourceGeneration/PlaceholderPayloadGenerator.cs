using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace MsgHatch.SourceGeneration;

/// <summary>
/// Adds a placeholder writer to each type with <c>[PlaceholderPayload]</c> (D18, section 4.10). The writer writes each
/// property with no boxing and no reflection. A type that is not <c>partial</c>, or that a type that is not
/// <c>partial</c> contains, gets the diagnostic <c>MSGHATCH001</c>.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class PlaceholderPayloadGenerator : IIncrementalGenerator
{
    private const string _attributeName = "MsgHatch.Templates.Placeholders.PlaceholderPayloadAttribute";

    private static readonly DiagnosticDescriptor _notPartial = new(
        "MSGHATCH001",
        "A placeholder payload type and each type that contains it must be partial",
        "The type '{0}' must be partial, so that the generator can add the placeholder writer of '{1}'. Add the modifier partial to its declaration.",
        "MsgHatch",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var payloads = context.SyntaxProvider.ForAttributeWithMetadataName(
            _attributeName,
            static (node, _) => node is TypeDeclarationSyntax,
            static (attributeContext, ct) => OutputOf(attributeContext, ct));
        context.RegisterSourceOutput(payloads, static (sourceContext, output) => output.AddTo(sourceContext));
    }

    private static PayloadOutput OutputOf(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        var type = (INamedTypeSymbol)context.TargetSymbol;
        var declaration = (TypeDeclarationSyntax)context.TargetNode;
        var notPartial = declaration.Modifiers.Any(SyntaxKind.PartialKeyword) ? ContainerThatIsNotPartial(type, ct) : declaration;
        return notPartial is null
            ? new PayloadOutput(HintNameOf(type), WriterSource.For(type, context.SemanticModel.Compilation), null)
            : new PayloadOutput(
                HintNameOf(type), null, EquatableDiagnostic.Of(_notPartial, notPartial.Identifier.GetLocation(), notPartial.Identifier.Text, type.Name));
    }

    /// <summary>
    /// A declaration of a containing type with no modifier <c>partial</c>. The partial declaration of the writer would
    /// give the compile error CS0260 there (G-13 of D385).
    /// </summary>
    private static TypeDeclarationSyntax? ContainerThatIsNotPartial(INamedTypeSymbol type, CancellationToken ct)
    {
        for (var container = type.ContainingType; container is not null; container = container.ContainingType)
        {
            foreach (var reference in container.DeclaringSyntaxReferences)
            {
                if (reference.GetSyntax(ct) is TypeDeclarationSyntax declaration && !declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
                {
                    return declaration;
                }
            }
        }

        return null;
    }

    private static string HintNameOf(INamedTypeSymbol type) =>
        new string([.. type.ToDisplayString().Select(static c => char.IsLetterOrDigit(c) || c == '.' ? c : '_')]) + ".PlaceholderWriter.g.cs";

    private sealed record PayloadOutput(string HintName, string? Source, EquatableDiagnostic? NotPartial)
    {
        public void AddTo(SourceProductionContext context)
        {
            if (Source is null)
            {
                context.ReportDiagnostic(NotPartial!.ToDiagnostic());
            }
            else
            {
                context.AddSource(HintName, Source);
            }
        }
    }
}
