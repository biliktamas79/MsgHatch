using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.Api.Client.DependencyInjection;
using MsgHatch.Templates.Api.Client.Tests.Unit.TestTypes;
using MsgHatch.Templates.DependencyInjection;
using MsgHatch.Templates.Management;
using MsgHatch.Templates.Placeholders;
using MsgHatch.Templates.Tests.Unit.TestTypes;

namespace MsgHatch.Templates.Api.Client.Tests.Unit;

/// <summary>
/// The requests of the template API client: the rules before a request (D234), the tenant of a key, the errors of a wrong
/// prefix and of a response that the contract does not allow (D233), and the log of the client host.
/// </summary>
/// <param name="folder">The temporary template folder of the test class.</param>
public sealed class TemplateApiClientRequestsUnitTests(TemplateFolder folder) : IClassFixture<TemplateFolder>
{
    private static readonly MessageType _type = new("Requests");

    private static readonly Dictionary<string, Func<ITemplateQueries, ITemplateCommands, Task<Failure?>>> _brokenRules = new()
    {
        ["a list with an empty company id"] = static async (queries, _) => (await queries.GetTemplatesAsync(new TemplateQuery { Scope = "" }, Ct)).Failure,
        ["a read with a part with a space"] = static async (queries, _) => (await queries.GetTemplateAsync(ALookup(part: "sub ject"), Ct)).Failure,
        ["a read with an empty language"] = static async (queries, _) => (await queries.GetTemplateAsync(ALookup(language: ""), Ct)).Failure,
        ["a check with a company id with a control character"] = static async (queries, _) =>
            (await queries.CheckTemplateAsync(ALookup(scope: "acme\u0001"), "Text", Ct)).Failure,
        ["a check of a text that is too long"] = static async (queries, _) => (await queries.CheckTemplateAsync(ALookup(), new string('x', 1_000_001), Ct)).Failure,
        ["a preview with a part with a space"] = static async (queries, _) => (await queries.PreviewTemplateAsync(ALookup(part: "sub ject"), "Text", Ct)).Failure,
        ["a preview of a text that is too long"] = static async (queries, _) =>
            (await queries.PreviewTemplateAsync(ALookup(), new string('x', 1_000_001), Ct)).Failure,
        ["a save of a text that is too long"] = static async (_, commands) => (await commands.SaveTemplateAsync(ALookup(), new string('x', 1_000_001), 0, Ct)).Failure,
        ["a save with a company id whose folder name has 256 characters"] = static async (_, commands) =>
            (await commands.SaveTemplateAsync(ALookup(scope: new string('A', 128)), "Text", 0, Ct)).Failure,
        ["a delete with a part that starts with a digit"] = static async (_, commands) => await commands.DeleteTemplateAsync(ALookup(part: "1subject"), Ct),
        ["a read of a text of the kind File"] = static async (queries, _) => (await queries.GetTemplateAsync(ALookup() with { Kind = TemplatePartKind.File }, Ct)).Failure,
        ["a read of a file with a capital letter"] = static async (queries, _) => (await queries.GetTemplateFileAsync(AFileLookup("Terms.pdf"), Ct)).Failure,
        ["a save of a file of another message type"] = static async (_, commands) =>
            (await commands.SaveTemplateFileAsync(AFileLookup() with { Type = _type }, new byte[] { 1 }, 0, Ct)).Failure,
        ["a delete of a file of the kind PlainText"] = static async (_, commands) =>
            await commands.DeleteTemplateFileAsync(AFileLookup() with { Kind = TemplatePartKind.PlainText }, Ct),
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> BrokenRuleRows => [.. _brokenRules.Keys];

    public static TheoryData<string, int, string, int> ProblemRows => new()
    {
        { "a problem of the API with its type", 404, """{"status":404,"detail":"No template.","errorType":{"code":404,"name":"NotFound","isTransient":false}}""", 404 },
        { "a problem of the API with a type of the consumer", 409, """{"status":409,"errorType":{"code":470,"name":"QuotaExceeded","isTransient":true}}""", 470 },
        { "a 401 of the host", 401, """{"title":"Unauthorized","status":401}""", 403 },
        { "a 403 of the host", 403, """{"title":"Forbidden","status":403}""", 403 },
        { "a 408 of the host", 408, """{"title":"Request Timeout","status":408}""", 503 },
        { "a 429 of the host", 429, """{"title":"Too Many Requests","status":429}""", 429 },
        { "a 500 of the host", 500, """{"title":"Internal Server Error","status":500}""", 500 },
        { "a 502 of a proxy with an HTML body", 502, "<html>Bad gateway</html>", 503 },
        { "a 503 of the host", 503, """{"title":"Service Unavailable","status":503}""", 503 },
        { "a 504 of a proxy with a JSON body that is not an object", 504, "[]", 503 },
    };

    [Theory]
    [MemberData(nameof(BrokenRuleRows))]
    public async Task Operation_InputThatBreaksARule_GivesValidationFailedWithNoRequest(string row)
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, "[]");
        await using var provider = ClientOn(handler);
        await using var scope = provider.CreateAsyncScope();

        // Act
        var error = await _brokenRules[row](scope.ServiceProvider.GetRequiredService<ITemplateQueries>(), scope.ServiceProvider.GetRequiredService<ITemplateCommands>());

        // Assert
        Assert.Equal((row, FailureTypes.ValidationFailed, 0), (row, error?.Type, handler.Uris.Count));
    }

    [Fact]
    public async Task Service_TenantKey_SendsTheTenantIdOnlyForATenant()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, "[]");
        await using var provider = ClientOn(handler);
        await using var scope = provider.CreateAsyncScope();

        // Act
        await scope.ServiceProvider.GetRequiredKeyedService<ITemplateQueries>(TenantKey.None).GetTemplatePartsAsync(type: null, Ct);
        await scope.ServiceProvider.GetRequiredKeyedService<ITemplateQueries>(TenantKey.For(new TenantId("t 1"))).GetTemplatePartsAsync(type: null, Ct);

        // Assert
        Assert.Equal("/templates/parts, /templates/parts?tenantId=t%201", string.Join(", ", handler.Uris.Select(static uri => uri.PathAndQuery)));
    }

    [Theory]
    [MemberData(nameof(ProblemRows))]
    public async Task GetTemplatePartsAsync_ProblemResponse_GivesTheErrorTypeOfTheRow(string row, int status, string body, int expectedCode)
    {
        // Arrange
        var handler = new StubHandler((HttpStatusCode)status, body);
        await using var provider = ClientOn(handler);
        await using var scope = provider.CreateAsyncScope();

        // Act
        var parts = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().GetTemplatePartsAsync(type: null, Ct);

        // Assert
        Assert.Equal((row, (int?)expectedCode, "/templates/parts"), (row, parts.Failure?.Type.Code, Assert.Single(handler.Uris).PathAndQuery));
    }

    [Theory]
    [InlineData("[null]", "a null item")]
    [InlineData("""[{"messageType":"1A","language":"en","companyId":null,"part":"subject","kind":"PlainText","version":1}]""", "a message type that is not a name")]
    [InlineData("""{"messageType":"A"}""", "an object in place of a list")]
    public async Task GetTemplatesAsync_ResponseThatTheContractDoesNotAllow_GivesSerializationFailed(string json, string row)
    {
        // Arrange
        await using var provider = ClientOn(new StubHandler(HttpStatusCode.OK, json));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var entries = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().GetTemplatesAsync(new TemplateQuery(), Ct);

        // Assert
        Assert.Equal((row, FailureTypes.SerializationFailed), (row, entries.Failure?.Type));
    }

    [Theory]
    [InlineData("[null]", "a null item")]
    [InlineData("""[{"registration":"","text":"Order"}]""", "an empty registration")]
    [InlineData("""[{"registration":"Email:A","text":null}]""", "a null text")]
    public async Task PreviewTemplateAsync_ResponseThatTheContractDoesNotAllow_GivesSerializationFailed(string json, string row)
    {
        // Arrange
        await using var provider = ClientOn(new StubHandler(HttpStatusCode.OK, json));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var previews = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().PreviewTemplateAsync(ALookup(), "Text", Ct);

        // Assert
        Assert.Equal((row, FailureTypes.SerializationFailed), (row, previews.Failure?.Type));
    }

    [Fact]
    public async Task PreviewTemplateAsync_LookupAndText_PostsTheTextToThePreviewRouteOfTheLookup()
    {
        // Arrange
        const string companyId = "acme-1";
        const string registration = "Email:Requests";
        const string previewText = "Order of Sample client";
        var handler = new StubHandler(HttpStatusCode.OK, $$"""[{"registration":"{{registration}}","text":"{{previewText}}"}]""");
        await using var provider = ClientOn(handler);
        await using var scope = provider.CreateAsyncScope();

        // Act
        var previews = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().PreviewTemplateAsync(ALookup(scope: companyId), "Order of {{Name}}", Ct);

        // Assert
        Assert.Equal(
            ($"/templates/Requests/en/subject/PlainText/preview?companyId={companyId}", new TemplatePreview(registration, previewText)),
            (Assert.Single(handler.Uris).PathAndQuery, Assert.Single(previews.Value)));
    }

    [Fact]
    public async Task Operation_PrefixThatTheHostDoesNotMap_GivesExceptionAndNotNotFound()
    {
        // Arrange
        await using var host = await HttpManagementHost.StartAsync<ITemplateQueries>(
            ServerServices(),
            static (services, configureHttp) => services.AddClientHost().UseTemplateApiClient(
                static o => { o.BaseAddress = HttpManagementHost.BaseAddress; o.Prefix = "/wrong"; }, configureHttp));

        // Act
        var parts = await host.Service(TenantKey.None).GetTemplatePartsAsync(type: null, Ct);

        // Assert
        Assert.Equal(FailureTypes.Exception, parts.Failure?.Type);
    }

    [Fact]
    public async Task Operations_CompanyIdAndTemplateText_OnlyTheEventsOfTheLoggingWrapperHoldTheCompanyId_D37()
    {
        // Arrange
        await using var host = await HttpManagementHost.StartAsync<ITemplateQueries>(
            ServerServices(), static (services, configureHttp) => services.AddClientHost().UseTemplateApiClient(HttpManagementHost.BaseAddress, configureHttp));
        var queries = host.Service(TenantKey.None);
        var commands = host.Client.GetRequiredService<ITemplateCommands>();
        const string companyId = "acme-secret";
        var lookup = ALookup(scope: companyId);

        // Act
        await commands.SaveTemplateAsync(lookup, "Secret text", 0, Ct);
        await queries.GetTemplatesAsync(new TemplateQuery { Type = _type, Scope = companyId }, Ct);
        await queries.GetTemplateAsync(lookup, Ct);
        await queries.CheckTemplateAsync(lookup, "Secret {{Nmae}}", Ct);
        await queries.PreviewTemplateAsync(lookup, "Secret {{Name}}", Ct);
        await commands.DeleteTemplateAsync(lookup, Ct);

        // Assert
        var records = host.Client.LogRecords();
        FakeLogRecord[] http =
            [.. records.Where(static record => record.Category?.StartsWith("System.Net.Http.HttpClient.MsgHatch.TemplateApi", StringComparison.Ordinal) == true)];
        FakeLogRecord[] wrapper = [.. records.Where(static record => record.Id.Id is >= 2017 and <= 2030)];
        Assert.Equal(
            (true, false, false, true),
            (http.Length > 0, http.Any(static record => record.ContainsText(companyId)), records.Any(static record => record.ContainsText("Secret")),
                wrapper.Any(static record => record.GetStructuredStateValue("CompanyId") == companyId)));
    }

    [Fact]
    public async Task GetTemplateFileAsync_ResponseWithTheVersionAsTheETag_GivesTheBytesAndTheVersionFromTheRouteOfTheFile_D617()
    {
        // Arrange
        const string fileHex = "25504446";
        var handler = new BytesHandler(HttpStatusCode.OK, Convert.FromHexString(fileHex), "\"638000000000000001\"");
        await using var provider = ClientOn(handler);
        await using var scope = provider.CreateAsyncScope();

        // Act
        var file = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().GetTemplateFileAsync(AFileLookup(scope: "acme 1", language: "hu-HU"), Ct);

        // Assert
        Assert.Equal(
            ("/templates/files/hu-HU/terms.pdf?companyId=acme%201", fileHex, 638_000_000_000_000_001),
            (Assert.Single(handler.Uris).PathAndQuery, Convert.ToHexString(file.Value.Content.Span), file.Value.Key.Version));
    }

    [Theory]
    [InlineData("no ETag", null)]
    [InlineData("a weak ETag", "W/\"1\"")]
    [InlineData("an ETag that is not a number", "\"v1\"")]
    public async Task GetTemplateFileAsync_ResponseWithNoVersion_GivesSerializationFailed(string row, string? entityTag)
    {
        // Arrange
        await using var provider = ClientOn(new BytesHandler(HttpStatusCode.OK, [1], entityTag));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var file = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().GetTemplateFileAsync(AFileLookup(), Ct);

        // Assert
        Assert.Equal((row, FailureTypes.SerializationFailed), (row, file.Failure?.Type));
    }

    [Theory]
    [InlineData("a 413 of the host with no body", 413, "", 400)]
    [InlineData("a 413 of the host with a problem with no error type", 413, """{"title":"Payload Too Large","status":413}""", 400)]
    [InlineData("a problem of the API with its type", 409, """{"status":409,"detail":"Stored.","errorType":{"code":409,"name":"Conflict","isTransient":false}}""", 409)]
    [InlineData("a 503 of the host", 503, """{"title":"Service Unavailable","status":503}""", 503)]
    [InlineData("a 500 of the host with a body that is not JSON", 500, "<html>Error</html>", 500)]
    public async Task SaveTemplateFileAsync_ProblemResponse_GivesTheErrorTypeOfTheRow(string row, int status, string body, int expectedCode)
    {
        // Arrange
        await using var provider = ClientOn(new StubHandler((HttpStatusCode)status, body));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var saved = await scope.ServiceProvider.GetRequiredService<ITemplateCommands>().SaveTemplateFileAsync(AFileLookup(), new byte[] { 1 }, 0, Ct);

        // Assert
        Assert.Equal((row, (int?)expectedCode), (row, saved.Failure?.Type.Code));
    }

    [Theory]
    [InlineData(16, null, 1)]
    [InlineData(17, 400, 0)]
    public async Task SaveTemplateFileAsync_MaxFileBytesOfTheConfiguration_SendsOnlyAFileWithinTheLimit(int bytes, int? expectedCode, int expectedRequests)
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, """{"messageType":"Attachments","language":"en","companyId":null,"part":"terms.pdf","kind":"File","version":"1"}""");
        await using var provider = ClientOn(handler, new Dictionary<string, string?> { ["MsgHatch:TemplateFiles:MaxFileBytes"] = "16" });
        await using var scope = provider.CreateAsyncScope();

        // Act
        var saved = await scope.ServiceProvider.GetRequiredService<ITemplateCommands>().SaveTemplateFileAsync(AFileLookup(), new byte[bytes], 0, Ct);

        // Assert
        Assert.Equal((expectedCode, expectedRequests), (saved.Failure?.Type.Code, handler.Uris.Count));
    }

    [Fact]
    public async Task DeleteTemplateFileAsync_ConnectionThatFails_GivesUnavailable()
    {
        // Arrange
        await using var provider = new ServiceCollection().AddClientHost()
            .UseTemplateApiClient(HttpManagementHost.BaseAddress, static http => http.ConfigurePrimaryHttpMessageHandler(static () => new FailingHandler()))
            .Services.Build();
        await using var scope = provider.CreateAsyncScope();

        // Act
        var error = await scope.ServiceProvider.GetRequiredService<ITemplateCommands>().DeleteTemplateFileAsync(AFileLookup(), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
    }

    [Fact]
    public async Task GetTemplateFileAsync_CancelledToken_GivesOperationCancelled()
    {
        // Arrange
        await using var provider = ClientOn(new BytesHandler(HttpStatusCode.OK, [1], "\"1\""));
        await using var scope = provider.CreateAsyncScope();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancellation.CancelAsync();

        // Act
        var file = await scope.ServiceProvider.GetRequiredService<ITemplateQueries>().GetTemplateFileAsync(AFileLookup(), cancellation.Token);

        // Assert
        Assert.Equal(FailureTypes.OperationCancelled, file.Failure?.Type);
    }

    private static ServiceProvider ClientOn(HttpMessageHandler handler, IReadOnlyDictionary<string, string?>? configuration = null) =>
        new ServiceCollection().AddClientHost(configuration)
            .UseTemplateApiClient(HttpManagementHost.BaseAddress, http => http.ConfigurePrimaryHttpMessageHandler(() => handler))
            .Services.Build();

    private Action<IServiceCollection> ServerServices() =>
        ManagerHost.Services(b => b.UseFileTemplates(folder.Root).AddOrderEmailEngine(
            PlaceholderTemplates.Engine<OrderEmail>, _type.Name, samples: [TemplateEngineRegistrations.ASample("Secret sample")]));

    private static TemplateLookup ALookup(string language = "en", string? scope = null, string part = "subject") =>
        new(_type, language, scope, part, TemplatePartKind.PlainText);

    private static TemplateLookup AFileLookup(string name = "terms.pdf", string? scope = null, string language = "en") =>
        new(TemplateAttachments.Type, language, scope, name, TemplatePartKind.File);

    /// <summary>A primary HTTP handler that gives each request the same bytes with an optional ETag, and records the URI of each request.</summary>
    private sealed class BytesHandler(HttpStatusCode status, byte[] content, string? entityTag) : HttpMessageHandler
    {
        public List<Uri> Uris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Uris.Add(request.RequestUri!);
            var response = new HttpResponseMessage(status) { Content = new ByteArrayContent(content) };
            if (entityTag is not null)
            {
                response.Headers.TryAddWithoutValidation("ETag", entityTag);
            }

            return Task.FromResult(response);
        }
    }

    /// <summary>A primary HTTP handler whose connection fails.</summary>
    private sealed class FailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException(HttpRequestError.ConnectionError, "The connection failed.");
    }
}
