using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.Api.Contracts;
using MsgHatch.Templates.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Templates.Management;
using NSubstitute;
using NSubstitute.Extensions;

namespace MsgHatch.Templates.AspNetCore.Tests.Unit;

/// <summary>The template endpoints (section 4.22, D224) on a <c>TestServer</c> with a substitute of both template interfaces for each key.</summary>
public sealed partial class TemplateEndpointsUnitTests : IAsyncLifetime
{
    private const string _path = "/templates/OrderShipped/hu/subject/PlainText";

    private const string _storeText = @"The file C:\data\templates\companies\acme\OrderShipped.hu.subject.txt is locked.";

    private static readonly TemplateLookup _lookup = new(new MessageType("OrderShipped"), "hu", Scope: null, "subject", TemplatePartKind.PlainText);

    private TemplateEndpointHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _host = await TemplateEndpointHost.StartAsync(TemplateEndpointHost.AllowEachTenant);

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    public static TheoryData<string, string, string?, string> RouteRows => new()
    {
        { "GET", "/templates", null, nameof(ITemplateQueries.GetTemplatesAsync) },
        { "GET", _path, null, nameof(ITemplateQueries.GetTemplateAsync) },
        { "PUT", _path, """{"text":"Rendelés","version":0}""", nameof(ITemplateCommands.SaveTemplateAsync) },
        { "DELETE", _path, null, nameof(ITemplateCommands.DeleteTemplateAsync) },
        { "GET", "/templates/parts", null, nameof(ITemplateQueries.GetTemplatePartsAsync) },
        { "POST", $"{_path}/check", """{"text":"Rendelés"}""", nameof(ITemplateQueries.CheckTemplateAsync) },
        { "POST", $"{_path}/preview", """{"text":"Rendelés"}""", nameof(ITemplateQueries.PreviewTemplateAsync) },
    };

    public static TheoryData<string, string, string> InvalidValueRows => new()
    {
        { "a message type that is not a name", "GET", "/templates/1Order/hu/subject/PlainText" },
        { "a kind in small letters", "GET", "/templates/OrderShipped/hu/subject/plaintext" },
        { "an unknown kind", "PUT", "/templates/OrderShipped/hu/subject/Text" },
        { "an unknown kind of a delete", "DELETE", "/templates/OrderShipped/hu/subject/Markdown" },
        { "an empty tenant id", "GET", $"{_path}?tenantId=" },
        { "a tenant id with a control character", "DELETE", $"{_path}?tenantId=t%01" },
        { "a message type filter that is not a name", "GET", "/templates?messageType=Order-Shipped" },
        { "an empty tenant id of a list", "GET", "/templates?tenantId=" },
        { "an unknown kind of a check", "POST", "/templates/OrderShipped/hu/subject/Text/check" },
        { "an unknown kind of a preview", "POST", "/templates/OrderShipped/hu/subject/Text/preview" },
        { "an empty tenant id of a preview", "POST", $"{_path}/preview?tenantId=" },
        { "a message type filter of the parts that is not a name", "GET", "/templates/parts?messageType=1A" },
    };

    public static TheoryData<string, string> InvalidBodyRows => new()
    {
        { "invalid JSON", "{" },
        { "the JSON null", "null" },
        { "no version", """{"text":"Rendelés"}""" },
        { "no text", """{"version":0}""" },
        { "a null text", """{"text":null,"version":0}""" },
    };

    public static TheoryData<string, Failure> ServerErrorRows => new()
    {
        { "Unavailable", new Failure(FailureTypes.Unavailable, _storeText) },
        { "Exception", new Failure(FailureTypes.Exception, _storeText) },
        { "Conflict with an exception", new Failure(FailureTypes.Conflict, _storeText, new IOException(_storeText)) },
        { "SerializationFailed with no exception", new Failure(FailureTypes.SerializationFailed, _storeText) },
    };

    public static TheoryData<int, HttpStatusCode> ErrorRows => new()
    {
        { 400, HttpStatusCode.BadRequest },
        { 403, HttpStatusCode.Forbidden },
        { 404, HttpStatusCode.NotFound },
        { 409, HttpStatusCode.Conflict },
        { 410, HttpStatusCode.Gone },
        { 415, HttpStatusCode.InternalServerError },
        { 422, HttpStatusCode.UnprocessableEntity },
        { 426, HttpStatusCode.InternalServerError },
        { 429, HttpStatusCode.TooManyRequests },
        { 460, (HttpStatusCode)499 },
        { 499, HttpStatusCode.InternalServerError },
        { 500, HttpStatusCode.InternalServerError },
        { 503, HttpStatusCode.ServiceUnavailable },
    };

    [Theory]
    [MemberData(nameof(RouteRows))]
    public async Task Route_Request_CallsTheMatchingManagerMethodOneTime(string method, string path, string? body, string expected)
    {
        // Act
        await _host.Client.SendAsync(RequestOf(method, path, body), Ct);

        // Assert
        Assert.Equal([expected], _host.Manager.ReceivedCalls().Select(static call => call.GetMethodInfo().Name));
    }

    [Theory]
    [MemberData(nameof(RouteRows))]
    public async Task Route_TenantId_CallsOnlyTheManagerOfThatTenant(string method, string path, string? body, string expected)
    {
        // Act
        await _host.Client.SendAsync(RequestOf(method, $"{path}?tenantId=t2", body), Ct);

        // Assert
        Assert.Equal([expected], _host.T2Manager.ReceivedCalls().Select(static call => call.GetMethodInfo().Name));
        Assert.Empty(_host.Manager.ReceivedCalls());
    }

    [Theory]
    [InlineData("/templates", null, null)]
    [InlineData("/templates?messageType=OrderShipped", "OrderShipped", null)]
    [InlineData("/templates?messageType=OrderShipped&companyId=42", "OrderShipped", "42")]
    [InlineData("/templates?companyId=acme-1", null, "acme-1")]
    public async Task GetTemplates_Query_GivesTheFiltersToTheManager(string path, string? messageType, string? companyId)
    {
        // Act
        await _host.Client.SendAsync(RequestOf("GET", path, null), Ct);

        // Assert
        await _host.Manager.Received(1).GetTemplatesAsync(
            new TemplateQuery { Type = messageType is null ? null : new MessageType(messageType), Scope = companyId }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PutTemplate_PathQueryAndBody_SavesTheLookupTheTextAndTheVersion()
    {
        // Arrange
        const string companyId = "42";
        const string text = "Rendelés {{Name}} ő";
        const long version = 5;

        // Act
        await _host.Client.SendAsync(RequestOf("PUT", $"{_path}?companyId={companyId}", $$"""{"text":"{{text}}","version":{{version}}}"""), Ct);

        // Assert
        await _host.Manager.Received(1).SaveTemplateAsync(_lookup with { Scope = companyId }, text, version, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("DELETE")]
    public async Task Route_TemplatePathWithNoCompany_GivesTheLookupWithNoScope(string method)
    {
        // Act
        await _host.Client.SendAsync(RequestOf(method, "/templates/OrderShipped/en/body/Html", null), Ct);

        // Assert
        var lookup = Assert.Single(_host.Manager.ReceivedCalls()).GetArguments()[0];
        Assert.Equal(new TemplateLookup(new MessageType("OrderShipped"), "en", Scope: null, "body", TemplatePartKind.Html), lookup);
    }

    [Fact]
    public async Task GetTemplates_Entries_Gives200WithTheEntriesAndNoTemplateId()
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf("GET", "/templates", null), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK,
                """[{"messageType":"A","language":"en","companyId":null,"part":"subject","kind":"PlainText","version":"5","versionText":"Version five"},{"messageType":"A","language":"hu","companyId":"42","part":"body","kind":"Html","version":"6","versionText":null}]"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
        await _host.Manager.Received(1).GetTemplatesAsync(new TemplateQuery {  }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetTemplate_Source_Gives200WithTheLookupTheVersionAndTheTextAndNoTemplateId()
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf("GET", $"{_path}?companyId=42", null), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK,
                """{"messageType":"OrderShipped","language":"hu","companyId":"42","part":"subject","kind":"PlainText","version":"5","text":"Order of {{Name}}","versionText":null}"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
        await _host.Manager.Received(1).GetTemplateAsync(_lookup with { Scope = "42" }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PutTemplate_SavedEntry_Gives200WithTheEntry()
    {
        // Arrange
        const string text = "Rendelés";

        // Act
        var response = await _host.Client.SendAsync(RequestOf("PUT", _path, $$"""{"text":"{{text}}","version":0}"""), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK, """{"messageType":"OrderShipped","language":"hu","companyId":null,"part":"subject","kind":"PlainText","version":"7","versionText":null}"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
        await _host.Manager.Received(1).SaveTemplateAsync(_lookup, text, 0, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(8 * 1024 * 1024, HttpStatusCode.OK)]
    [InlineData((8 * 1024 * 1024) + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task PutTemplate_BodySize_GivesTheStatusOfTheSizeLimit_D385(int bytes, HttpStatusCode expected)
    {
        // Arrange
        const string start = "{\"text\":\"";
        const string end = "\",\"version\":0}";
        var body = start + new string('a', bytes - start.Length - end.Length) + end; // H-9: the limit of a body is 8 MiB
        var request = RequestOf("PUT", _path, body);
        request.Headers.ExpectContinue = true; // With no header, Kestrel on Linux closes the connection while the client still sends, and the client gets no 413
        await using var host = await TemplateEndpointHost.StartAsync(onKestrel: true);

        // Act
        var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((bytes, expected), (bytes, response.StatusCode));
    }

    [Fact]
    public async Task DeleteTemplate_NoError_Gives204()
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf("DELETE", _path, null), Ct);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await _host.Manager.Received(1).DeleteTemplateAsync(_lookup, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetTemplateParts_Parts_Gives200WithEachPartItsEnginesAndItsSampleFlag()
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf("GET", "/templates/parts?messageType=A", null), Ct);

        // Assert
        await _host.Manager.Received(1).GetTemplatePartsAsync(new MessageType("A"), Arg.Any<CancellationToken>());
        Assert.Equal(
            (HttpStatusCode.OK, """[{"messageType":"A","part":"subject","kind":"PlainText","engines":["placeholder","liquid"],"hasSample":true}]"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task PostCheck_PathQueryAndBody_Gives200WithTheIssuesOfTheLookupAndTheText()
    {
        // Arrange
        const string companyId = "42";
        const string text = "Rendelés {{Name";

        // Act
        var response = await _host.Client.SendAsync(RequestOf("POST", $"{_path}/check?companyId={companyId}", $$"""{"text":"{{text}}"}"""), Ct);

        // Assert
        await _host.Manager.Received(1).CheckTemplateAsync(_lookup with { Scope = companyId }, text, Arg.Any<CancellationToken>());
        Assert.Equal(
            (HttpStatusCode.OK, """[{"message":"An issue.","line":2,"column":5},{"message":"Another issue.","line":null,"column":null}]"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
    }

    [Fact]
    public async Task PostPreview_PathQueryAndBody_Gives200WithThePreviewsOfTheLookupAndTheText()
    {
        // Arrange
        const string companyId = "42";
        const string text = "Rendelés {{Name}}";

        // Act
        var response = await _host.Client.SendAsync(RequestOf("POST", $"{_path}/preview?companyId={companyId}", $$"""{"text":"{{text}}"}"""), Ct);

        // Assert
        await _host.Manager.Received(1).PreviewTemplateAsync(_lookup with { Scope = companyId }, text, Arg.Any<CancellationToken>());
        var body = await response.Content.ReadFromJsonAsync(TemplateEndpointJson.Default.IReadOnlyListTemplatePreviewResponse, Ct);
        Assert.Equal(
            (HttpStatusCode.OK, "Email:A: Rendelés Minta, Sms:A: <p>Minta</p>"),
            (response.StatusCode, string.Join(", ", body!.Select(static preview => $"{preview.Registration}: {preview.Text}"))));
    }

    [Theory]
    [MemberData(nameof(InvalidPreviewBodyRows))]
    public async Task PostPreview_InvalidBody_Gives400AndCallsNoManager(string row, string body)
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf("POST", $"{_path}/preview", body), Ct);

        // Assert
        Assert.Equal((row, HttpStatusCode.BadRequest, 0), (row, response.StatusCode, _host.Manager.ReceivedCalls().Count()));
    }

    public static TheoryData<string, string> InvalidPreviewBodyRows => new()
    {
        { "invalid JSON", "{" },
        { "the JSON null", "null" },
        { "no text", "{}" },
        { "a null text", """{"text":null}""" },
    };

    [Fact]
    public async Task PostPreview_BodyThatIsNotJson_Gives415AndCallsNoManager()
    {
        // Arrange
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_path}/preview")
        {
            Content = new StringContent("""{"text":"Rendelés"}""", Encoding.UTF8, "text/plain"),
        };

        // Act
        var response = await _host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.UnsupportedMediaType, 0), (response.StatusCode, _host.Manager.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task PostPreview_CharsetThatIsUnknown_Gives415AndCallsNoManager_H10()
    {
        // Arrange
        var content = new StringContent("""{"text":"Rendelés"}""", Encoding.UTF8, "application/json");
        content.Headers.ContentType!.CharSet = "bogus"; // H-10: a charset that .NET does not know
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_path}/preview") { Content = content };

        // Act
        var response = await _host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.UnsupportedMediaType, 0), (response.StatusCode, _host.Manager.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task PostCheck_BodyThatIsNotJson_Gives415AndCallsNoManager()
    {
        // Arrange
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_path}/check")
        {
            Content = new StringContent("""{"text":"Rendelés"}""", Encoding.UTF8, "text/plain"),
        };

        // Act
        var response = await _host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.UnsupportedMediaType, 0), (response.StatusCode, _host.Manager.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(InvalidValueRows))]
    public async Task Route_InvalidPathOrQueryValue_Gives400AndCallsNoManager(string row, string method, string path)
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf(method, path, method is "PUT" or "POST" ? """{"text":"a","version":0}""" : null), Ct);

        // Assert
        Assert.Equal(
            (row, HttpStatusCode.BadRequest, 0),
            (row, response.StatusCode, _host.Manager.ReceivedCalls().Count() + _host.T2Manager.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(InvalidBodyRows))]
    public async Task PutTemplate_InvalidBody_Gives400AndCallsNoManager(string row, string body)
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf("PUT", _path, body), Ct);

        // Assert
        Assert.Equal((row, HttpStatusCode.BadRequest, 0), (row, response.StatusCode, _host.Manager.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task PutTemplate_BodyThatIsNotJson_Gives415AndCallsNoManager()
    {
        // Arrange
        using var request = new HttpRequestMessage(HttpMethod.Put, _path)
        {
            Content = new StringContent("""{"text":"Rendelés","version":0}""", Encoding.UTF8, "text/plain"),
        };

        // Act
        var response = await _host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.UnsupportedMediaType, 0), (response.StatusCode, _host.Manager.ReceivedCalls().Count()));
    }

    [Theory]
    [MemberData(nameof(ErrorRows))]
    public async Task PutTemplate_ManagerError_GivesItsStatusWithAProblemDetailsOfTheErrorNameAndErrorType(int errorCode, HttpStatusCode expected)
    {
        // Arrange
        const string text = "Rendelés";
        var error = new Failure(FailureTypeOf(errorCode), "The manager failed.");
        _host.Manager.Configure().SaveTemplateAsync(default, default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<TemplateEntry>.ForFailure(error)));

        // Act
        var response = await _host.Client.SendAsync(RequestOf("PUT", _path, $$"""{"text":"{{text}}","version":0}"""), Ct);

        // Assert
        var problem = await ProblemOf(response);
        Assert.Equal(
            (expected, error.Type.Name, FailureTypeBody.From(error.Type)),
            (response.StatusCode, problem.Title, problem.FailureType));
        await _host.Manager.Received(1).SaveTemplateAsync(_lookup, text, 0, Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(ServerErrorRows))]
    public async Task GetTemplate_ServerError_GivesADetailWithNoMessageOfTheErrorAndItsErrorType_D367(string row, Failure error)
    {
        // Arrange
        _host.Manager.Configure().GetTemplateAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<TemplateSource>.ForFailure(error)));

        // Act
        var problem = await ProblemOf(await _host.Client.SendAsync(RequestOf("GET", _path, null), Ct));

        // Assert
        Assert.Equal((row, FailureTypeBody.From(error.Type)), (row, problem.FailureType));
        Assert.DoesNotContain(_storeText, Assert.IsType<string>(problem.Detail), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTemplate_NotFoundWithNoException_GivesItsMessageAsTheDetail_D367()
    {
        // Arrange
        var error = new Failure(FailureTypes.NotFound, "The template is not stored.");
        _host.Manager.Configure().GetTemplateAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<TemplateSource>.ForFailure(error)));

        // Act
        var problem = await ProblemOf(await _host.Client.SendAsync(RequestOf("GET", _path, null), Ct));

        // Assert
        Assert.Equal((error.Message, FailureTypeBody.From(FailureTypes.NotFound)), (problem.Detail, problem.FailureType));
    }

    [Theory]
    [MemberData(nameof(ErrorRows))]
    public async Task EachOtherRoute_ManagerError_GivesItsStatus(int errorCode, HttpStatusCode expected)
    {
        // Arrange
        const string text = "Rendelés";
        var body = $$"""{"text":"{{text}}"}""";
        var error = new Failure(FailureTypeOf(errorCode));
        _host.Manager.Configure().GetTemplatesAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<TemplateEntry>>.ForFailure(error)));
        _host.Manager.Configure().GetTemplateAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<TemplateSource>.ForFailure(error)));
        _host.Manager.Configure().DeleteTemplateAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(error));
        _host.Manager.Configure().GetTemplatePartsAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<TemplatePartInfo>>.ForFailure(error)));
        _host.Manager.Configure().CheckTemplateAsync(default, default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<TemplateIssue>>.ForFailure(error)));
        _host.Manager.Configure().PreviewTemplateAsync(default, default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<TemplatePreview>>.ForFailure(error)));

        // Act
        var list = await _host.Client.SendAsync(RequestOf("GET", "/templates", null), Ct);
        var read = await _host.Client.SendAsync(RequestOf("GET", _path, null), Ct);
        var delete = await _host.Client.SendAsync(RequestOf("DELETE", _path, null), Ct);
        var parts = await _host.Client.SendAsync(RequestOf("GET", "/templates/parts", null), Ct);
        var check = await _host.Client.SendAsync(RequestOf("POST", $"{_path}/check", body), Ct);
        var preview = await _host.Client.SendAsync(RequestOf("POST", $"{_path}/preview", body), Ct);

        // Assert
        Assert.Equal(
            (expected, expected, expected, expected, expected, expected),
            (list.StatusCode, read.StatusCode, delete.StatusCode, parts.StatusCode, check.StatusCode, preview.StatusCode));
        await _host.Manager.Received(1).GetTemplatesAsync(new TemplateQuery {  }, Arg.Any<CancellationToken>());
        await _host.Manager.Received(1).GetTemplateAsync(_lookup, Arg.Any<CancellationToken>());
        await _host.Manager.Received(1).DeleteTemplateAsync(_lookup, Arg.Any<CancellationToken>());
        await _host.Manager.Received(1).GetTemplatePartsAsync(null, Arg.Any<CancellationToken>());
        await _host.Manager.Received(1).CheckTemplateAsync(_lookup, text, Arg.Any<CancellationToken>());
        await _host.Manager.Received(1).PreviewTemplateAsync(_lookup, text, Arg.Any<CancellationToken>());
    }

    private static FailureType FailureTypeOf(int code) => FailureTypes.Find(code)!;

    private static async Task<(string? Title, string? Detail, FailureTypeBody? FailureType)> ProblemOf(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var root = document.RootElement;
        return (
            root.GetProperty("title").GetString(),
            root.GetProperty("detail").GetString(),
            root.TryGetProperty("errorType", out var errorType) ? errorType.Deserialize(ApiErrorJson.Default.FailureTypeBody) : null);
    }

    private static HttpRequestMessage RequestOf(string method, string path, string? body) =>
        new(new HttpMethod(method), path) { Content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json") };
}
