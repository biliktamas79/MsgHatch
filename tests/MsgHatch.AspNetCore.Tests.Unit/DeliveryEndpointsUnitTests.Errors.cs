using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using MsgHatch.Api.Contracts;
using MsgHatch.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

public sealed partial class DeliveryEndpointsUnitTests
{
    [Fact]
    public async Task GetChannels_TenantId_UsesTheQueriesOfThatTenant()
    {
        // Act
        await _host.Client.GetAsync(new Uri("/delivery/channels?tenantId=t2", UriKind.Relative), Ct);

        // Assert
        Assert.Equal((1, 0), (_host.T2Queries.ReceivedCalls().Count(), _host.Calls.Count()));
        await _host.T2Queries.Received(1).GetChannelsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetChannels_NoTenantId_UsesTheQueriesOfNoTenant()
    {
        // Act
        await _host.Client.GetAsync(new Uri("/delivery/channels", UriKind.Relative), Ct);

        // Assert
        Assert.Equal((1, 0), (_host.Queries.ReceivedCalls().Count(), _host.T2Calls.Count()));
        await _host.Queries.Received(1).GetChannelsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RetryOutgoing_TenantId_UsesTheCommandsOfThatTenant()
    {
        // Act
        await _host.Client.SendAsync(RequestOf("POST", "/delivery/outbox/retry?tenantId=t2", """{"channel":"Test"}"""), Ct);

        // Assert
        Assert.Equal((1, 0), (_host.T2Commands.ReceivedCalls().Count(), _host.Calls.Count()));
        await _host.T2Commands.Received(1).RetryOutgoingAsync(new OutboxQuery { Channel = TestChannel.Id }, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("POST", "/delivery/channels/Test/pause", "{}")]
    [InlineData("POST", "/delivery/channels/Test/resume", "{}")]
    [InlineData("POST", "/delivery/purge", """{"finishedBeforeUtc":"2030-01-01T00:00:00Z","maxCount":10}""")]
    [InlineData("DELETE", "/delivery/test-data", null)]
    public async Task GlobalRoute_TenantId_Gives400WithTheErrorTypeAndCallsNoService(string method, string path, string? body)
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf(method, $"{path}?tenantId=t2", body), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.BadRequest, (int?)FailureTypes.ValidationFailed.Code, 0, 0),
            (response.StatusCode, await ErrorCodeOf(response), _host.Calls.Count(), _host.T2Calls.Count()));
    }

    public static TheoryData<int, HttpStatusCode> ErrorRows => new()
    {
        { 400, HttpStatusCode.BadRequest },
        { 401, HttpStatusCode.ServiceUnavailable },
        { 403, HttpStatusCode.Forbidden },
        { 404, HttpStatusCode.NotFound },
        { 409, HttpStatusCode.Conflict },
        { 410, HttpStatusCode.Gone },
        { 415, HttpStatusCode.InternalServerError },
        { 422, HttpStatusCode.UnprocessableEntity },
        { 424, HttpStatusCode.ServiceUnavailable },
        { 429, HttpStatusCode.TooManyRequests },
        { 460, (HttpStatusCode)499 },
        { 500, HttpStatusCode.InternalServerError },
        { 503, HttpStatusCode.ServiceUnavailable },
    };

    public static TheoryData<string, Failure> ServerErrorRows => new()
    {
        { "Unavailable", new Failure(FailureTypes.Unavailable, _storeText) },
        { "Exception", new Failure(FailureTypes.Exception, _storeText) },
        { "Conflict with an exception", new Failure(FailureTypes.Conflict, _storeText, new IOException(_storeText)) },
        { "SerializationFailed with no exception", new Failure(FailureTypes.SerializationFailed, _storeText) },
    };

    [Theory]
    [MemberData(nameof(ErrorRows))]
    public async Task Routes_QueryOrCommandError_GiveTheStatusOfErrorProblemsWithTheTitleAndTheErrorType(int errorCode, HttpStatusCode expected)
    {
        // Arrange
        var error = new Failure(FailureTypes.Find(errorCode)!, "The store failed.");
        _host.Queries.GetOutgoingMessageAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<OutgoingMessageDetail>.ForFailure(error)));
        _host.Queries.GetOutgoingContentAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<MessageContent>.ForFailure(error)));
        _host.Commands.ResumeChannelAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(error));
        _host.Commands.DeleteTestDataAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<DeletedMessages>.ForFailure(error)));
        (string, string?, int?) problem = ($"{expected}", error.Type.Name, error.Type.Code);

        // Act
        var detail = StatusTitleAndCodeOf(await ProblemOf(await _host.Client.SendAsync(RequestOf("GET", $"/delivery/outbox/{_id}", body: null), Ct)));
        var content = StatusTitleAndCodeOf(await ProblemOf(await _host.Client.SendAsync(RequestOf("GET", $"/delivery/outbox/{_id}/content", body: null), Ct)));
        var resume = StatusTitleAndCodeOf(await ProblemOf(await _host.Client.SendAsync(RequestOf("POST", "/delivery/channels/Test/resume", body: "{}"), Ct)));
        var testData = StatusTitleAndCodeOf(await ProblemOf(await _host.Client.SendAsync(RequestOf("DELETE", "/delivery/test-data", body: null), Ct)));

        // Assert
        Assert.Equal((problem, problem, problem, problem), (detail, content, resume, testData));
        await _host.Queries.Received(1).GetOutgoingMessageAsync(_id, Arg.Any<CancellationToken>());
        await _host.Queries.Received(1).GetOutgoingContentAsync(_id, Arg.Any<CancellationToken>());
        await _host.Commands.Received(1).ResumeChannelAsync(TestChannel.Id, Arg.Any<CancellationToken>());
        await _host.Commands.Received(1).DeleteTestDataAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(ServerErrorRows))]
    public async Task GetOutgoingMessage_ServerError_GivesADetailWithNoMessageOfTheErrorAndItsErrorType_D367(string row, Failure error)
    {
        // Arrange
        _host.Queries.GetOutgoingMessageAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<OutgoingMessageDetail>.ForFailure(error)));

        // Act
        var problem = await ProblemOf(await _host.Client.SendAsync(RequestOf("GET", $"/delivery/outbox/{_id}", body: null), Ct));

        // Assert
        Assert.Equal((row, (int?)error.Type.Code), (row, problem.ErrorCode));
        Assert.DoesNotContain(_storeText, Assert.IsType<string>(problem.Detail), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetOutgoingMessage_NotFoundWithNoException_GivesItsMessageAsTheDetail_D367()
    {
        // Arrange
        var error = new Failure(FailureTypes.NotFound, $"The outbox has no outgoing message with the id {_id}.");
        _host.Queries.GetOutgoingMessageAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<OutgoingMessageDetail>.ForFailure(error)));

        // Act
        var problem = await ProblemOf(await _host.Client.SendAsync(RequestOf("GET", $"/delivery/outbox/{_id}", body: null), Ct));

        // Assert
        Assert.Equal((error.Message, (int?)FailureTypes.NotFound.Code), (problem.Detail, problem.ErrorCode));
    }

    [Fact]
    public async Task DeleteTestData_Commands_CallsTheCommandsOfNoTenantAndGivesBothCounts()
    {
        // Arrange
        _host.Commands.DeleteTestDataAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<DeletedMessages>.ForValue(new DeletedMessages(2, 5))));

        // Act
        var response = await _host.Client.SendAsync(RequestOf("DELETE", "/delivery/test-data", body: null), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.OK, """{"inboxMessages":2,"outboxMessages":5,"attachmentDays":0,"staticVersions":0}""", 1),
            (response.StatusCode, await response.Content.ReadAsStringAsync(Ct), _host.Commands.ReceivedCalls().Count()));
        await _host.Commands.Received(1).DeleteTestDataAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("/delivery/outbox?status=Unknown")]
    [InlineData("/delivery/outbox?limit=ten")]
    [InlineData("/delivery/outbox?after=2030-01-01_x")]
    [InlineData("/delivery/outbox?targetKind=User")]
    [InlineData("/delivery/outbox?targetKind=Tenant&targetId=1")]
    [InlineData("/delivery/outbox?ids=not-a-guid")]
    [InlineData("/delivery/inbox?createdFromUtc=yesterday")]
    [InlineData("/delivery/traffic?includeTest=yes")]
    [InlineData("/delivery/channels?tenantId=")]
    [InlineData("/delivery/outbox?channel=bad-name")]
    [InlineData("/delivery/inbox?messageType=1x")]
    public async Task Query_InvalidValue_Gives400WithTheErrorTypeAndCallsNoService(string path)
    {
        // Act
        var response = await _host.Client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.BadRequest, (int?)FailureTypes.ValidationFailed.Code, 0),
            (response.StatusCode, await ErrorCodeOf(response), _host.Calls.Count()));
    }

    [Theory]
    [InlineData("no body", null)]
    [InlineData("a text body", "text/plain")]
    public async Task Resume_NoJsonContentType_Gives415AndCallsNoService_D385(string row, string? mediaType)
    {
        // Arrange
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/delivery/channels/Test/resume", UriKind.Relative))
        {
            Content = mediaType is null ? null : new StringContent("{}", Encoding.UTF8, mediaType), // G-9: a form of another site
        };

        // Act
        var response = await _host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((row, HttpStatusCode.UnsupportedMediaType, 0), (row, response.StatusCode, _host.Calls.Count()));
    }

    [Fact]
    public async Task Pause_CharsetThatIsUnknown_Gives415AndCallsNoService_H10()
    {
        // Arrange
        var content = new StringContent("""{"note":"x"}""", Encoding.UTF8, "application/json");
        content.Headers.ContentType!.CharSet = "bogus"; // H-10: a charset that .NET does not know
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/delivery/channels/Test/pause", UriKind.Relative)) { Content = content };

        // Act
        var response = await _host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.UnsupportedMediaType, 0), (response.StatusCode, _host.Calls.Count()));
    }

    [Fact]
    public async Task Pause_BodyThatIsNotJson_Gives415AndCallsNoService()
    {
        // Arrange
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/delivery/channels/Test/pause", UriKind.Relative))
        {
            Content = new StringContent("""{"note":"x"}""", Encoding.UTF8, "text/plain"),
        };

        // Act
        var response = await _host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal((HttpStatusCode.UnsupportedMediaType, 0), (response.StatusCode, _host.Calls.Count()));
    }

    [Fact]
    public async Task Purge_BodyWithNoMaxCount_Gives400WithTheErrorTypeAndCallsNoService()
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf("POST", "/delivery/purge", """{"finishedBeforeUtc":"2030-01-01T00:00:00Z"}"""), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.BadRequest, (int?)FailureTypes.ValidationFailed.Code, 0),
            (response.StatusCode, await ErrorCodeOf(response), _host.Calls.Count()));
    }

    [Theory]
    [InlineData("/delivery/inbox/retry", """{"status":2}""")]
    [InlineData("/delivery/outbox/retry", """{"status":2}""")]
    [InlineData("/delivery/outbox/retry", """{"targetKind":0,"targetId":"1"}""")]
    public async Task Retry_EnumAsAnInteger_Gives400WithTheErrorTypeAndCallsNoService_D385(string path, string body)
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf("POST", path, body), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.BadRequest, (int?)FailureTypes.ValidationFailed.Code, 0),
            (response.StatusCode, await ErrorCodeOf(response), _host.Calls.Count()));
    }

    [Fact]
    public async Task RetryOutgoing_BodyThatIsNotJson_Gives400WithTheErrorTypeAndCallsNoService()
    {
        // Act
        var response = await _host.Client.SendAsync(RequestOf("POST", "/delivery/outbox/retry", "{ not json"), Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.BadRequest, (int?)FailureTypes.ValidationFailed.Code, 0),
            (response.StatusCode, await ErrorCodeOf(response), _host.Calls.Count()));
    }

    [Fact]
    public async Task CancelOutgoing_BodyWithAWrongMemberName_Gives400AndCancelsNothing()
    {
        // Arrange
        var request = RequestOf("POST", "/delivery/outbox/cancel", """{"chanel":"Email"}"""); // chanel is a wrong name of channel

        // Act
        var response = await _host.Client.SendAsync(request, Ct);

        // Assert
        Assert.Equal(
            (HttpStatusCode.BadRequest, (int?)FailureTypes.ValidationFailed.Code, 0),
            (response.StatusCode, await ErrorCodeOf(response), _host.Calls.Count()));
    }

    [Fact]
    public async Task ContentRoute_HostWithOnlyTheOverviewGroup_Gives404()
    {
        // Arrange
        await using var host = await DeliveryHost.StartAsync(content: false);

        // Act
        var response = await host.Client.GetAsync(new Uri($"/delivery/outbox/{_id}/content", UriKind.Relative), Ct);

        // Assert
        Assert.Equal((HttpStatusCode.NotFound, 0), (response.StatusCode, host.Calls.Count()));
    }

    [Fact]
    public async Task OverviewRoute_HostWithOnlyTheContentGroup_Gives404()
    {
        // Arrange
        await using var host = await DeliveryHost.StartAsync(overview: false);

        // Act
        var response = await host.Client.GetAsync(new Uri("/delivery/channels", UriKind.Relative), Ct);

        // Assert
        Assert.Equal((HttpStatusCode.NotFound, 0), (response.StatusCode, host.Calls.Count()));
    }

    [Theory]
    [InlineData(DeliveryHost.AdminRole, "/delivery/channels", HttpStatusCode.OK, 1)]
    [InlineData(DeliveryHost.ContentRole, "/delivery/channels", HttpStatusCode.Forbidden, 0)]
    [InlineData(DeliveryHost.ContentRole, "/delivery/outbox/7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31/content", HttpStatusCode.OK, 1)]
    [InlineData(DeliveryHost.AdminRole, "/delivery/outbox/7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31/content", HttpStatusCode.Forbidden, 0)]
    public async Task Group_PolicyOfTheOtherGroup_DoesNotApply(string role, string path, HttpStatusCode expected, int expectedCalls)
    {
        // Arrange
        _host.Queries.GetChannelsAsync(Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelStatus>>.ForValue([])));
        _host.Queries.GetOutgoingContentAsync(default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<MessageContent>.ForValue(new MessageContent(Guid.Empty, "{}"))));
        using var client = _host.ClientWithRoles(role);

        // Act
        var response = await client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        // Assert
        Assert.Equal((expected, expectedCalls), (response.StatusCode, _host.Calls.Count()));
    }
}
