using System.Net;
using System.Text;
using System.Text.Json;
using MsgHatch.Api.Contracts;
using MsgHatch.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.Extensions;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The registry endpoints (section 4.20) on a <c>TestServer</c> with an <see cref="IRegistryWriter"/> substitute.</summary>
public sealed partial class RegistryEndpointsUnitTests : IAsyncLifetime
{
    private RegistryHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _host = await RegistryHost.StartAsync();

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    public static TheoryData<string, string, string?, string> RouteRows => new()
    {
        { "GET", "/registry/channels", null, nameof(IRegistryWriter.GetEntriesAsync) },
        { "PUT", "/registry/channels/Test", """{"enabled":true,"revision":0}""", nameof(IRegistryWriter.SaveChannelAsync) },
        { "DELETE", "/registry/channels/Test", null, nameof(IRegistryWriter.ResetChannelAsync) },
        { "GET", "/registry/message-types", null, nameof(IRegistryWriter.GetEntriesAsync) },
        { "PUT", "/registry/message-types/TestEvent", """{"enabled":false,"revision":2}""", nameof(IRegistryWriter.SaveMessageTypeAsync) },
        { "DELETE", "/registry/message-types/TestEvent", null, nameof(IRegistryWriter.ResetMessageTypeAsync) },
    };

    [Theory]
    [MemberData(nameof(RouteRows))]
    public async Task Route_Request_CallsTheMatchingWriterMethodOneTime(string method, string path, string? body, string expected)
    {
        // Act
        await _host.Client.SendAsync(RequestOf(method, path, body), Ct);

        // Assert
        Assert.Equal([expected], _host.Writer.ReceivedCalls().Select(static call => call.GetMethodInfo().Name));
    }

    [Fact]
    public async Task PutChannel_Body_SavesTheEntryOfThePathAndTheBody()
    {
        // Arrange
        const string displayName = "Shop email";
        const string description = "Értesítő ő";
        const int revision = 3;
        var body = $$"""{"displayName":"{{displayName}}","description":"{{description}}","enabled":false,"revision":{{revision}}}""";

        // Act
        await _host.Client.SendAsync(RequestOf("PUT", $"/registry/channels/{TestChannel.Id.Name}", body), Ct);

        // Assert
        await _host.Writer.Received(1).SaveChannelAsync(
            new ChannelEntry(TestChannel.Id, displayName, description, Enabled: false, revision, default), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PutMessageType_Body_SavesTheEntryWithTheDisabledChannelsOfTheBody()
    {
        // Arrange
        const string body = """{"enabled":true,"revision":1,"disabledChannels":["Second","Test"]}""";

        // Act
        await _host.Client.SendAsync(RequestOf("PUT", "/registry/message-types/TestEvent", body), Ct);

        // Assert
        await _host.Writer.Received(1).SaveMessageTypeAsync(
            Arg.Is<MessageTypeEntry>(entry =>
                entry.Type == new MessageType("TestEvent") && entry.DisplayName == null && entry.Description == null && entry.Enabled
                && entry.Revision == 1 && entry.DisabledChannels.SequenceEqual(new[] { TestChannel.SecondId, TestChannel.Id })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PutChannel_SavedEntry_Gives200WithTheSavedEntry()
    {
        // Arrange
        const string displayName = "Shop email";
        const int revision = 3;
        var body = $$"""{"displayName":"{{displayName}}","enabled":false,"revision":{{revision}}}""";

        // Act
        var response = await _host.Client.SendAsync(RequestOf("PUT", $"/registry/channels/{TestChannel.Id.Name}", body), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK,
                $$"""{"channel":"{{TestChannel.Id.Name}}","displayName":"{{displayName}}","description":null,"enabled":false,"revision":4,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
        await _host.Writer.Received(1).SaveChannelAsync(
            new ChannelEntry(TestChannel.Id, displayName, null, Enabled: false, revision, default), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PutMessageType_SavedEntry_Gives200WithTheSavedEntry()
    {
        // Arrange
        const int revision = 0;
        var type = new MessageType("TestEvent");
        var body = $$"""{"enabled":false,"revision":{{revision}},"disabledChannels":["{{TestChannel.SecondId.Name}}"]}""";

        // Act
        var response = await _host.Client.SendAsync(RequestOf("PUT", $"/registry/message-types/{type.Name}", body), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK,
                $$"""{"type":"{{type.Name}}","displayName":null,"description":null,"enabled":false,"disabledChannels":["{{TestChannel.SecondId.Name}}"],"revision":1,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}"""),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct)));
        await _host.Writer.Received(1).SaveMessageTypeAsync(
            Arg.Is<MessageTypeEntry>(entry =>
                entry.Type == type && !entry.Enabled && entry.Revision == revision && entry.DisabledChannels.SequenceEqual(new[] { TestChannel.SecondId })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetChannels_StoredEntryOfOneChannel_GivesEachChannelWithItsEntryAndItsRevisionOrNoEntryAndTheRevision0()
    {
        // Arrange
        WriterGives(new RegistryEntries([new ChannelEntry(TestChannel.SecondId, null, null, true, 4, TestHost.Start.UtcDateTime)], []));

        // Act
        var json = await _host.Client.GetStringAsync(new Uri("/registry/channels", UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            """[{"id":"Test","name":"Test channel","description":null,"features":"None","enabled":true,"revision":0,"current":null,"entry":null},"""
            + """{"id":"Second","name":"Second test channel","description":null,"features":"GroupDelivery","enabled":true,"revision":4,"current":null,"entry":"""
            + """{"channel":"Second","displayName":null,"description":null,"enabled":true,"revision":4,"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}}]""",
            json);
        await _host.Writer.Received(1).GetEntriesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetMessageTypes_StoredEntry_GivesEachMessageTypeWithItsChannelsItsEntryAndTheRevisionOfItsEntry()
    {
        // Arrange
        const int revision = 2;
        var type = new MessageType("TestEvent");
        WriterGives(new RegistryEntries([], [new MessageTypeEntry(type, null, null, true, [], revision, TestHost.Start.UtcDateTime)]));

        // Act
        var json = await _host.Client.GetStringAsync(new Uri("/registry/message-types", UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            $$"""[{"name":"{{type.Name}}","displayName":null,"description":null,"channels":["Test","Second"],"enabled":true,"disabledChannels":[],"revision":{{revision}},"entry":"""
            + $$$"""{"type":"{{{type.Name}}}","displayName":null,"description":null,"enabled":true,"disabledChannels":[],"revision":{{{revision}}},"lastModifiedAtUtc":"2030-01-01T00:00:00Z"}}]""",
            json);
        await _host.Writer.Received(1).GetEntriesAsync(Arg.Any<CancellationToken>());
    }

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
    [MemberData(nameof(ErrorRows))]
    public async Task PutChannel_WriterError_GivesItsStatusWithAProblemDetailsOfTheErrorName(int errorCode, HttpStatusCode expected)
    {
        // Arrange
        var error = new Failure(FailureTypeOf(errorCode), "The writer failed.");
        _host.Writer.Configure().SaveChannelAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<ChannelEntry>.ForFailure(error)));

        // Act
        var response = await _host.Client.SendAsync(RequestOf("PUT", "/registry/channels/Test", """{"enabled":true,"revision":0}"""), Ct);

        // Assert
        Assert.Equal((expected, error.Type.Name), (response.StatusCode, await TitleOf(response)));
        await _host.Writer.Received(1).SaveChannelAsync(
            Arg.Is<ChannelEntry>(static entry => entry.Channel == TestChannel.Id && entry.Enabled && entry.Revision == 0), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(ErrorRows))]
    public async Task Routes_WriterOrQueryError_GiveTheProblemBodyWithTheTitleAndTheErrorType(int errorCode, HttpStatusCode expected)
    {
        // Arrange
        var error = new Failure(FailureTypeOf(errorCode), "The writer failed.");
        _host.Writer.GetEntriesAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<RegistryEntries>.ForFailure(error)));
        _host.Writer.Configure().SaveMessageTypeAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<MessageTypeEntry>.ForFailure(error)));
        _host.Writer.ResetChannelAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(error));
        (string, string?, int?) problem = ($"{expected}", error.Type.Name, error.Type.Code);

        // Act
        var channels = StatusTitleAndCodeOf(await ProblemOf(await _host.Client.SendAsync(RequestOf("GET", "/registry/channels", body: null), Ct)));
        var types = StatusTitleAndCodeOf(await ProblemOf(await _host.Client.SendAsync(RequestOf("GET", "/registry/message-types", body: null), Ct)));
        var save = StatusTitleAndCodeOf(await ProblemOf(
            await _host.Client.SendAsync(RequestOf("PUT", "/registry/message-types/TestEvent", """{"enabled":true,"revision":0}"""), Ct)));
        var reset = StatusTitleAndCodeOf(await ProblemOf(await _host.Client.SendAsync(RequestOf("DELETE", "/registry/channels/Test", body: null), Ct)));

        // Assert
        Assert.Equal((problem, problem, problem, problem), (channels, types, save, reset));
        await _host.Writer.Received(2).GetEntriesAsync(Arg.Any<CancellationToken>());
        await _host.Writer.Received(1).SaveMessageTypeAsync(
            Arg.Is<MessageTypeEntry>(static entry => entry.Type == new MessageType("TestEvent") && entry.Enabled && entry.Revision == 0), Arg.Any<CancellationToken>());
        await _host.Writer.Received(1).ResetChannelAsync(TestChannel.Id, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("PUT", "/registry/channels/not-a-name", """{"enabled":true,"revision":0}""")]
    [InlineData("PUT", "/registry/channels/Test", "{ not json")]
    [InlineData("PUT", "/registry/message-types/TestEvent", """{"enabled":true}""")]
    [InlineData("DELETE", "/registry/message-types/not-a-name", null)]
    public async Task Route_InvalidRequest_GivesTheErrorTypeValidationFailed(string method, string path, string? body)
    {
        // Act
        var problem = await ProblemOf(await _host.Client.SendAsync(RequestOf(method, path, body), Ct));

        // Assert
        Assert.Equal(
            ($"{HttpStatusCode.BadRequest}", (string?)FailureTypes.ValidationFailed.Name, (int?)FailureTypes.ValidationFailed.Code),
            (problem.Status, problem.Title, problem.ErrorCode));
        Assert.Empty(_host.Writer.ReceivedCalls());
    }

    [Fact]
    public async Task PutMessageType_WriterConflict_Gives409()
    {
        // Arrange
        _host.Writer.Configure().SaveMessageTypeAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<MessageTypeEntry>.ForFailure(new Failure(FailureTypes.Conflict))));

        // Act
        var response = await _host.Client.SendAsync(RequestOf("PUT", "/registry/message-types/TestEvent", """{"enabled":true,"revision":0}"""), Ct);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await _host.Writer.Received(1).SaveMessageTypeAsync(
            Arg.Is<MessageTypeEntry>(static entry => entry.Type == new MessageType("TestEvent") && entry.Enabled && entry.Revision == 0), Arg.Any<CancellationToken>());
    }

    public static TheoryData<string, string> DeleteRows => new()
    {
        { "/registry/channels/Test", nameof(IRegistryWriter.ResetChannelAsync) },
        { "/registry/message-types/TestEvent", nameof(IRegistryWriter.ResetMessageTypeAsync) },
    };

    [Theory]
    [MemberData(nameof(DeleteRows))]
    public async Task Delete_Success_Gives204(string path, string member)
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf("DELETE", path, body: null), Ct);

        // Assert
        Assert.Equal((member, HttpStatusCode.NoContent), (member, response.StatusCode));
        Assert.Equal([member], _host.Writer.ReceivedCalls().Select(static call => call.GetMethodInfo().Name));
    }

    [Theory]
    [MemberData(nameof(DeleteRows))]
    public async Task Delete_WriterError_GivesItsStatus(string path, string member)
    {
        // Arrange
        var error = ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Unavailable));
        _host.Writer.ResetChannelAsync(default, Ct).ReturnsForAnyArgs(error);
        _host.Writer.ResetMessageTypeAsync(default, Ct).ReturnsForAnyArgs(error);

        // Act
        var response = await _host.Client.SendAsync(RequestOf("DELETE", path, body: null), Ct);

        // Assert
        Assert.Equal((member, HttpStatusCode.ServiceUnavailable), (member, response.StatusCode));
        Assert.Equal([member], _host.Writer.ReceivedCalls().Select(static call => call.GetMethodInfo().Name));
    }

    public static TheoryData<string> GetRows => ["/registry/channels", "/registry/message-types"];

    [Theory]
    [MemberData(nameof(GetRows))]
    public async Task Get_WriterUnavailable_Gives503(string path)
    {
        // Arrange
        _host.Writer.GetEntriesAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<RegistryEntries>.ForFailure(new Failure(FailureTypes.Unavailable))));

        // Act
        var response = await _host.Client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        await _host.Writer.Received(1).GetEntriesAsync(Arg.Any<CancellationToken>());
    }

    public static TheoryData<string, string, string?> InvalidRequestRows => new()
    {
        { "PUT", "/registry/channels/not-a-name", """{"enabled":true,"revision":0}""" },
        { "PUT", "/registry/channels/Test", """{"revision":0}""" },
        { "PUT", "/registry/channels/Test", "null" },
        { "PUT", "/registry/channels/Test", "{ not json" },
        { "PUT", "/registry/message-types/not-a-name", """{"enabled":true,"revision":0}""" },
        { "PUT", "/registry/message-types/TestEvent", """{"enabled":true,"revision":0,"disabledChannels":["not a name"]}""" },
        { "PUT", "/registry/message-types/TestEvent", """{"enabled":true}""" },
        { "DELETE", "/registry/channels/not-a-name", null },
        { "DELETE", "/registry/message-types/not-a-name", null },
    };

    [Theory]
    [MemberData(nameof(InvalidRequestRows))]
    public async Task Route_InvalidRequest_Gives400AndCallsNoWriter(string method, string path, string? body)
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf(method, path, body), Ct);

        // Assert
        Assert.Equal((HttpStatusCode.BadRequest, 0), (response.StatusCode, _host.Writer.ReceivedCalls().Count()));
    }

    [Fact]
    public async Task PutChannel_BodyThatIsNotJson_Gives415AndCallsNoWriter()
    {
        // Arrange
        using var request = new HttpRequestMessage(HttpMethod.Put, "/registry/channels/Test")
        {
            Content = new StringContent("""{"enabled":true,"revision":0}""", Encoding.UTF8, "text/plain"),
        };

        // Act
        var response = await _host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.UnsupportedMediaType, 0), (response.StatusCode, _host.Writer.ReceivedCalls().Count()));
    }

    private void WriterGives(RegistryEntries entries) =>
        _host.Writer.GetEntriesAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<RegistryEntries>.ForValue(entries)));

    private static FailureType FailureTypeOf(int code) => FailureTypes.Find(code)!;

    private static async Task<string?> TitleOf(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return problem.RootElement.GetProperty("title").GetString();
    }

    private static async Task<(string Status, string? Title, string? Detail, int? ErrorCode)> ProblemOf(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var root = problem.RootElement;
        return (
            $"{response.StatusCode}",
            root.GetProperty("title").GetString(),
            root.TryGetProperty("detail", out var detail) ? detail.GetString() : null,
            root.TryGetProperty("errorType", out var errorType) ? errorType.Deserialize(ApiErrorJson.Default.FailureTypeBody)?.Code : null);
    }

    private static (string Status, string? Title, int? ErrorCode) StatusTitleAndCodeOf((string Status, string? Title, string? Detail, int? ErrorCode) problem) =>
        (problem.Status, problem.Title, problem.ErrorCode);

    private static HttpRequestMessage RequestOf(string method, string path, string? body) =>
        new(new HttpMethod(method), path) { Content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json") };
}
