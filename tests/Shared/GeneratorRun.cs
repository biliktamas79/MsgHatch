using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MsgHatch.Templates.Api.Contracts;
using MsgHatch.Templates.Placeholders;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// Runs one generator with <see cref="CSharpGeneratorDriver"/> on source text, and compiles the result with the source of
/// <c>ErrorProblems</c> and the contracts packages, which a client package compiles too (D233). The test projects of both
/// generator projects use it.
/// </summary>
internal sealed record GeneratorRun(
    IReadOnlyList<Diagnostic> GeneratorDiagnostics, IReadOnlyList<Diagnostic> CompileErrors, IReadOnlyList<Diagnostic> CompileWarnings,
    IReadOnlyList<string> HintNames, IReadOnlyList<string> Sources)
{
    private static readonly MetadataReference[] _references =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat([typeof(PlaceholderPayloadAttribute).Assembly.Location, typeof(TemplateResponseJson).Assembly.Location, typeof(Api.Contracts.FailureTypeBody).Assembly.Location])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(static path => MetadataReference.CreateFromFile(path)),
    ];

    private static readonly string _errorProblems = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Shared", "ErrorProblems.Responses.cs"));

    public static GeneratorRun Of(string source, IIncrementalGenerator generator, CancellationToken ct)
    {
        var options = new CSharpParseOptions(LanguageVersion.Latest);
        var compilation = CompilationOf(CSharpSyntaxTree.ParseText(source, options, cancellationToken: ct), options, ct);
        var driver = CSharpGeneratorDriver.Create([generator.AsSourceGenerator()], parseOptions: options)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, ct);
        var compiled = output.GetDiagnostics(ct);
        return new GeneratorRun(
            diagnostics,
            [.. compiled.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)],
            [.. compiled.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning)],
            [.. driver.GetRunResult().GeneratedTrees.Select(static tree => Path.GetFileName(tree.FilePath))],
            [.. driver.GetRunResult().GeneratedTrees.Select(tree => tree.GetText(ct).ToString())]);
    }

    /// <summary>
    /// Runs the generator on the source, and again after an edit of the same file, with the tracked steps of the driver.
    /// It gives the reason of each source output of the second run, so a test sees whether the cache of the pipeline holds.
    /// </summary>
    public static IReadOnlyList<IncrementalStepRunReason> OutputReasonsOfAnEdit(
        string source, string editedSource, IIncrementalGenerator generator, CancellationToken ct)
    {
        var options = new CSharpParseOptions(LanguageVersion.Latest);
        var tree = CSharpSyntaxTree.ParseText(source, options, path: "Input.cs", cancellationToken: ct);
        var compilation = CompilationOf(tree, options, ct);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [generator.AsSourceGenerator()],
            parseOptions: options,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(compilation, ct);
        var edited = compilation.ReplaceSyntaxTree(tree, CSharpSyntaxTree.ParseText(editedSource, options, path: "Input.cs", cancellationToken: ct));
        return
        [
            .. driver.RunGenerators(edited, ct).GetRunResult().Results[0].TrackedOutputSteps
                .SelectMany(static steps => steps.Value).SelectMany(static step => step.Outputs).Select(static output => output.Reason),
        ];
    }

    private static CSharpCompilation CompilationOf(SyntaxTree source, CSharpParseOptions options, CancellationToken ct) =>
        CSharpCompilation.Create(
            "GeneratorInput",
            [source, CSharpSyntaxTree.ParseText(_errorProblems, options, cancellationToken: ct)],
            _references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
}
