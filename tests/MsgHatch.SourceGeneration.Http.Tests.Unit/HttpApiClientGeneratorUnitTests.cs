using System.Globalization;
using Microsoft.CodeAnalysis;
using MsgHatch.SourceGeneration.Http.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.SourceGeneration.Http.Tests.Unit;

/// <summary>
/// The tests of the generator of the HTTP API clients (D236): its diagnostics and its output through
/// <c>CSharpGeneratorDriver</c>, and the generated client of <see cref="IShapesApi"/>, which the generator writes as an
/// analyzer of this project.
/// </summary>
public sealed partial class HttpApiClientGeneratorUnitTests
{
    private const string _usings = """
        using System;
        using System.Collections.Generic;
        using System.Threading;
        using System.Threading.Tasks;
        using MsgHatch.Domain.Failures;
        using MsgHatch.Http;
        using MsgHatch.Templates;
        using MsgHatch.Templates.Api.Contracts;

        namespace Consumer;

        """;

    private static readonly string[] _attributeFiles = ["Microsoft.CodeAnalysis.EmbeddedAttribute.cs", "MsgHatch.Http.Attributes.g.cs"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, string, string> DiagnosticRows => new()
    {
        { "a generic interface", "[HttpApi(typeof(TemplateRequestJson), typeof(TemplateResponseJson))] internal interface ITestApi<T> { }", "MSGHATCH002" },
        { "a nested interface", "internal static class Outer { [HttpApi(typeof(TemplateRequestJson), typeof(TemplateResponseJson))] internal interface ITestApi { } }", "MSGHATCH002" },
        { "a request context that is not a JsonSerializerContext", "[HttpApi(typeof(string), typeof(TemplateResponseJson))] internal interface ITestApi { }", "MSGHATCH003" },
        { "a response context that is not a JsonSerializerContext", "[HttpApi(typeof(TemplateRequestJson), typeof(string))] internal interface ITestApi { }", "MSGHATCH003" },
        { "an HttpApi with one JSON context", "[HttpApi(typeof(TemplateResponseJson))] internal interface ITestApi { }", "MSGHATCH003" },
        { "an HttpApi with no JSON context", "[HttpApi] internal interface ITestApi { }", "MSGHATCH003" },
        { "a property", Api("string Name { get; }"), "MSGHATCH004" },
        { "a method with no HttpCall", Api("Task<Failure?> DeleteAsync(CancellationToken ct);"), "MSGHATCH004" },
        { "an HttpCall with no method and no route", Api("[HttpCall] Task<Failure?> DeleteAsync(CancellationToken ct);"), "MSGHATCH004" },
        { "the HTTP method HEAD", Api("""[HttpCall("HEAD", "")] Task<Failure?> HeadAsync(CancellationToken ct);"""), "MSGHATCH005" },
        { "a route value with no parameter", Api("""[HttpCall("GET", "/{id:guid}")] Task<Failure?> GetAsync(CancellationToken ct);"""), "MSGHATCH006" },
        {
            "a second body",
            Api("""[HttpCall("POST", "")] Task<Failure?> PostAsync([HttpBody] TemplateSaveRequest first, [HttpBody] TemplateSaveRequest second);"""),
            "MSGHATCH007"
        },
        { "a query value of a list", Api("""[HttpCall("GET", "")] Task<Failure?> GetAsync(List<string> names, CancellationToken ct);"""), "MSGHATCH008" },
        { "a read-only list of an unsupported type", Api("""[HttpCall("GET", "")] Task<Failure?> GetAsync(IReadOnlyList<Uri> uris, CancellationToken ct);"""), "MSGHATCH008" },
        { "a read-only list of nullable values", Api("""[HttpCall("GET", "")] Task<Failure?> GetAsync(IReadOnlyList<Guid?> ids, CancellationToken ct);"""), "MSGHATCH008" },
        { "a read-only list as a route value", Api("""[HttpCall("GET", "/{ids}")] Task<Failure?> GetAsync(IReadOnlyList<Guid> ids, CancellationToken ct);"""), "MSGHATCH008" },
        { "a nullable route value", Api("""[HttpCall("GET", "/{id}")] Task<Failure?> GetAsync(Guid? id, CancellationToken ct);"""), "MSGHATCH008" },
        { "a token that is not the last parameter", Api("""[HttpCall("GET", "")] Task<Failure?> GetAsync(CancellationToken ct, string name);"""), "MSGHATCH008" },
        { "a task of a string", Api("""[HttpCall("GET", "")] Task<string> GetAsync(CancellationToken ct);"""), "MSGHATCH009" },
        { "a value task", Api("""[HttpCall("DELETE", "")] ValueTask<Failure?> DeleteAsync(CancellationToken ct);"""), "MSGHATCH009" },
        { "an error that is not nullable", Api("""[HttpCall("DELETE", "")] Task<Failure> DeleteAsync(CancellationToken ct);"""), "MSGHATCH009" },
        { "a response type that is not in the context", Api("""[HttpCall("GET", "")] Task<FailureOr<Uri>> GetAsync(CancellationToken ct);"""), "MSGHATCH010" },
        { "a body type that is not in the context", Api("""[HttpCall("POST", "")] Task<Failure?> PostAsync([HttpBody] Uri body);"""), "MSGHATCH010" },
        { "a body type only in the response context", Api("""[HttpCall("POST", "")] Task<Failure?> PostAsync([HttpBody] TemplateEntryResponse body);"""), "MSGHATCH010" },
        { "a response type only in the request context", Api("""[HttpCall("GET", "")] Task<FailureOr<TemplateSaveRequest>> GetAsync(CancellationToken ct);"""), "MSGHATCH010" },
    };

    [Theory]
    [MemberData(nameof(DiagnosticRows))]
    public void Generate_InterfaceThatTheGeneratorCannotWrite_ReportsItsErrorAndAddsNoClient(string row, string source, string expected)
    {
        // Act
        var run = GeneratorRun.Of(_usings + source, new HttpApiClientGenerator(), Ct);

        // Assert
        Assert.Equal(
            (row, $"{expected} {DiagnosticSeverity.Error}", string.Join(", ", _attributeFiles)),
            (row, string.Join(", ", run.GeneratorDiagnostics.Select(static d => $"{d.Id} {d.Severity}")), Joined(run.HintNames)));
    }

    public static TheoryData<string, string, string> DirectionRows => new()
    {
        { "a body type that the request context does not have", """[HttpCall("POST", "")] Task<Failure?> PostAsync([HttpBody] TemplateEntryResponse body);""", "TemplateRequestJson" },
        { "a response type that the response context does not have", """[HttpCall("GET", "")] Task<FailureOr<TemplateSaveRequest>> GetAsync(CancellationToken ct);""", "TemplateResponseJson" },
    };

    [Theory]
    [MemberData(nameof(DirectionRows))]
    public void Generate_TypeThatTheContextOfItsDirectionDoesNotHave_NamesTheContextOfTheDirection_D549(string row, string member, string context)
    {
        // Act
        var run = GeneratorRun.Of(_usings + Api(member), new HttpApiClientGenerator(), Ct);

        // Assert
        var diagnostic = Assert.Single(run.GeneratorDiagnostics);
        Assert.Equal(
            (row, "MSGHATCH010", true),
            (row, diagnostic.Id, diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains($"'{context}'", StringComparison.Ordinal)));
    }

    [Fact]
    public void Generate_InterfaceWithARequestAndAResponseContext_WritesTheBodyWithTheRequestContextAndReadsTheResponseWithTheResponseContext()
    {
        // Arrange
        var source = _usings + Api("""[HttpCall("PUT", "/{type}")] Task<FailureOr<TemplateEntryResponse>> SaveAsync(string type, [HttpBody] TemplateSaveRequest body, CancellationToken ct);""");

        // Act
        var run = GeneratorRun.Of(source, new HttpApiClientGenerator(), Ct);

        // Assert
        var client = Assert.Single(run.Sources, static text => text.Contains("class TestApi", StringComparison.Ordinal));
        Assert.Equal(
            ("", true, true),
            (Joined(run.CompileErrors),
                client.Contains("BodyOf(@body, global::MsgHatch.Templates.Api.Contracts.TemplateRequestJson.Default.TemplateSaveRequest)", StringComparison.Ordinal),
                client.Contains("ReadAsync(__request, global::MsgHatch.Templates.Api.Contracts.TemplateResponseJson.Default.TemplateEntryResponse,", StringComparison.Ordinal)));
    }

    [Fact]
    public void Generate_EditAfterAnInterfaceThatTheGeneratorCannotWrite_TakesItsOutputFromTheCache_G14()
    {
        // Arrange
        var source = _usings + Api("string Name { get; }");
        const string edit = "\n// An edit after the interface.\n";

        // Act
        var reasons = GeneratorRun.OutputReasonsOfAnEdit(source, source + edit, new HttpApiClientGenerator(), Ct);

        // Assert
        Assert.Equal([IncrementalStepRunReason.Cached], reasons);
    }

    [Fact]
    public void Generate_InterfaceOfEachSupportedShape_AddsAClientThatCompilesWithNoErrorAndNoWarning()
    {
        // Arrange
        var source = _usings + """
            [HttpApi(typeof(TemplateRequestJson), typeof(TemplateResponseJson))]
            internal interface IOrdersApi
            {
                [HttpCall("GET", "/{type}/{id:guid}/{count}/{flag}/{kind}")]
                Task<FailureOr<TemplateResponse>> GetAsync(
                    string type, Guid id, int count, bool flag, TemplatePartKind kind, string? text, Guid? key, long? number, bool? enabled,
                    TemplatePartKind? part, double ratio, decimal amount, byte small, CancellationToken ct);

                [HttpCall("GET", "")]
                Task<FailureOr<IReadOnlyList<TemplateEntryResponse>>> ListAsync(string? @class);

                [HttpCall("PUT", "/{type}")]
                Task<FailureOr<TemplateEntryResponse>> SaveAsync(string type, [HttpBody] TemplateSaveRequest body, CancellationToken ct);

                [HttpCall("POST", "/check")]
                Task<Failure?> CheckAsync([HttpBody] TemplateCheckRequest body, CancellationToken ct);

                [HttpCall("PATCH", "/{type}")]
                Task<Failure?> PatchAsync(string type, [HttpBody] TemplateCheckRequest body);

                [HttpCall("DELETE", "/{type}/{type}")]
                Task<Failure?> DeleteAsync(string type, CancellationToken ct);

                [HttpCall("GET", "/times/{at}")]
                Task<Failure?> TimesAsync(
                    DateTime at, DateTime? from, IReadOnlyList<Guid>? ids, IReadOnlyList<TemplatePartKind> kinds, IReadOnlyList<DateTime>? times,
                    IReadOnlyList<string> names, CancellationToken ct);
            }

            [HttpApi(typeof(TemplateRequestJson), typeof(TemplateResponseJson))]
            internal interface Orders
            {
            }
            """;

        // Act
        var run = GeneratorRun.Of(source, new HttpApiClientGenerator(), Ct);

        // Assert
        Assert.Equal(
            ("", "", "", $"Consumer.IOrdersApi.HttpClient.g.cs, Consumer.Orders.HttpClient.g.cs, {string.Join(", ", _attributeFiles)}"),
            (Joined(run.GeneratorDiagnostics), Joined(run.CompileErrors), Joined(run.CompileWarnings), Joined(run.HintNames)));
    }

    private static string Joined<T>(IEnumerable<T> values) =>
        string.Join(", ", values.Select(static value => value!.ToString()).Order(StringComparer.Ordinal));

    private static string Api(string members) => $$"""
        [HttpApi(typeof(TemplateRequestJson), typeof(TemplateResponseJson))]
        internal interface ITestApi
        {
            {{members}}
        }
        """;
}
