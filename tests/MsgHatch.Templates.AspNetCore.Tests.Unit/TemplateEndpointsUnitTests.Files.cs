using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Templates.Management;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Templates.AspNetCore.Tests.Unit;

/// <summary>The routes of the static files (D617): the bytes of <c>application/octet-stream</c>, the version as the ETag, and the limits of a body.</summary>
public sealed partial class TemplateEndpointsUnitTests
{
    private const string _filePath = "/templates/files/hu-HU/terms.pdf?companyId=acme";
    private const string _fileHex = "255044462D312E37";

    private static readonly TemplateLookup _fileLookup = new(TemplateAttachments.Type, "hu-HU", "acme", "terms.pdf", TemplatePartKind.File);

    [Fact]
    public async Task GetTemplateFile_StoredFile_Gives200WithTheBytesTheContentTypeAndTheVersionAsTheETag()
    {
        // Arrange
        _host.Manager.GetTemplateFileAsync(_fileLookup, Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(FailureOr<TemplateFile>.ForValue(new TemplateFile(new TemplateKey("C:\\host\\terms.pdf", 638_000_000_000_000_001), Convert.FromHexString(_fileHex)))));

        // Act
        var response = await _host.Client.SendAsync(FileRequestOf("GET", _filePath, content: null), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK, "application/octet-stream", "\"638000000000000001\"", _fileHex),
            (response.StatusCode, response.Content.Headers.ContentType?.MediaType, response.Headers.ETag?.Tag, Convert.ToHexString(await response.Content.ReadAsByteArrayAsync(Ct))));
    }

    [Fact]
    public async Task GetTemplateFile_MissingFile_Gives404WithTheErrorType()
    {
        // Arrange
        _host.Manager.GetTemplateFileAsync(_fileLookup, Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult<FailureOr<TemplateFile>>(new Failure(FailureTypes.NotFound, "No static file.")));

        // Act
        var response = await _host.Client.SendAsync(FileRequestOf("GET", _filePath, content: null), Ct);

        // Assert
        Assert.Equal((HttpStatusCode.NotFound, 404), (response.StatusCode, (await ProblemOf(response)).FailureType?.Code));
    }

    [Fact]
    public async Task PutTemplateFile_Bytes_GivesTheBytesAndTheVersionToTheManagerAndGives200WithTheEntry()
    {
        // Arrange
        byte[]? received = null;
        _host.Manager.SaveTemplateFileAsync(_fileLookup, Arg.Do<ReadOnlyMemory<byte>>(content => received = content.ToArray()), 5, Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(FailureOr<TemplateEntry>.ForValue(new TemplateEntry(_fileLookup, 7))));

        // Act
        var response = await _host.Client.SendAsync(FileRequestOf("PUT", $"{_filePath}&version=5", Convert.FromHexString(_fileHex)), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK, """{"messageType":"Attachments","language":"hu-HU","companyId":"acme","part":"terms.pdf","kind":"File","version":"7","versionText":null}""", _fileHex),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct), Convert.ToHexString(received!)));
    }

    [Fact]
    public async Task PutTemplateFile_NoVersion_Gives400WithValidationFailedAndCallsNoManager()
    {
        // Act
        var response = await _host.Client.SendAsync(FileRequestOf("PUT", _filePath, Convert.FromHexString(_fileHex)), Ct); // no query value version

        // Assert
        Assert.Equal((HttpStatusCode.BadRequest, 400, 0), (response.StatusCode, (await ProblemOf(response)).FailureType?.Code, _host.Manager.ReceivedCalls().Count()));
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("text/plain")]
    [InlineData(null)]
    public async Task PutTemplateFile_ContentTypeThatIsNotOctetStream_Gives415AndCallsNoManager(string? contentType)
    {
        // Arrange
        var request = FileRequestOf("PUT", $"{_filePath}&version=0", Convert.FromHexString(_fileHex));
        request.Content!.Headers.ContentType = contentType is null ? null : new MediaTypeHeaderValue(contentType); // not application/octet-stream

        // Act
        var response = await _host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((contentType, HttpStatusCode.UnsupportedMediaType, 0), (contentType, response.StatusCode, _host.Manager.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task DeleteTemplateFile_NoError_Gives204()
    {
        // Act
        var response = await _host.Client.SendAsync(FileRequestOf("DELETE", _filePath, content: null), Ct);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await _host.Manager.Received(1).DeleteTemplateFileAsync(_fileLookup, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(16, HttpStatusCode.OK)]
    [InlineData(17, HttpStatusCode.RequestEntityTooLarge)]
    public async Task PutTemplateFile_BodySize_GivesTheStatusOfTheMaxFileBytesOfTheOptions_D617(int bytes, HttpStatusCode expected)
    {
        // Arrange
        var request = FileRequestOf("PUT", $"{_filePath}&version=0", new byte[bytes]); // the limit of a body is MaxFileBytes, 16 in this test
        request.Headers.ExpectContinue = true; // With no header, Kestrel on Linux closes the connection while the client still sends, and the client gets no 413
        await using var host = await TemplateEndpointHost.StartAsync(
            onKestrel: true, services: static services => services.Configure<TemplateFileOptions>(static options => options.MaxFileBytes = 16));
        host.Manager.SaveTemplateFileAsync(default, default, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<TemplateEntry>.ForValue(new TemplateEntry(_fileLookup, 7))));

        // Act
        var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((bytes, expected), (bytes, response.StatusCode));
    }

    [Fact]
    public async Task PutTemplate_JsonBodyOfMoreThanMaxFileBytes_GivesTheLimitOfTheTextRoutes()
    {
        // Arrange
        const string body = """{"text":"Rendelés a 2030-as évre","version":0}""";
        var request = RequestOf("PUT", _path, body); // the body is larger than MaxFileBytes, and smaller than 8 MiB
        request.Headers.ExpectContinue = true;
        await using var host = await TemplateEndpointHost.StartAsync(
            onKestrel: true, services: static services => services.Configure<TemplateFileOptions>(static options => options.MaxFileBytes = 16));

        // Act
        var response = await host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetTemplateFile_TenantId_UsesTheQueriesOfTheTenant()
    {
        // Arrange
        _host.T2Manager.GetTemplateFileAsync(_fileLookup, Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(FailureOr<TemplateFile>.ForValue(new TemplateFile(new TemplateKey("terms", 3), Convert.FromHexString(_fileHex)))));

        // Act
        var response = await _host.Client.SendAsync(FileRequestOf("GET", $"{_filePath}&tenantId={TemplateEndpointHost.T2.Value}", content: null), Ct);

        // Assert
        Assert.Equal((HttpStatusCode.OK, 0), (response.StatusCode, _host.Manager.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task MapMsgHatchTemplates_AllowAnonymousOnTheGroup_ServesTheFileRoutes()
    {
        // Arrange
        var management = Substitute.For<ITemplateManagement>();
        management.DeleteTemplateFileAsync(Arg.Any<TemplateLookup>(), Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult<Failure?>(null));
        await using var host = await RouteGroupHost.StartAsync(static routes => routes.MapMsgHatchTemplates().AllowAnonymous(), services => AddTemplates(services, management));

        // Act
        using var response = await host.Client.DeleteAsync("/templates/files/en/terms.pdf", Ct);

        // Assert
        Assert.Equal((HttpStatusCode.NoContent, 1), (response.StatusCode, management.ReceivedCalls().Count()));
    }

    private static HttpRequestMessage FileRequestOf(string method, string path, byte[]? content) =>
        new(new HttpMethod(method), path)
        {
            Content = content is null ? null : new ByteArrayContent(content) { Headers = { ContentType = new MediaTypeHeaderValue("application/octet-stream") } },
        };
}
