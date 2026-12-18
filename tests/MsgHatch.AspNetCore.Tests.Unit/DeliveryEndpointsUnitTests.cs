using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Api.Contracts;
using MsgHatch.AspNetCore.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.AspNetCore.Tests.Unit;

/// <summary>The delivery endpoints (section 4.19) on a <c>TestServer</c> with substitutes of <see cref="IDeliveryQueries"/> and <see cref="IDeliveryCommands"/>.</summary>
public sealed partial class DeliveryEndpointsUnitTests : IAsyncLifetime
{
    private const string _storeText = @"The file C:\data\inbox\tenants\acme\pending\1.json is locked.";

    private static readonly Guid _id = new("7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31");
    private static readonly DateTime _time = new(2030, 1, 1, 10, 0, 0, DateTimeKind.Utc);
    private DeliveryHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        _host = await DeliveryHost.StartAsync(configureOverview: DeliveryHost.AllowEachTenant, configureContent: DeliveryHost.AllowEachTenant);

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    public static TheoryData<string, string, string?, string> RouteRows => new()
    {
        { "GET", "/delivery/channels", null, nameof(IDeliveryQueries.GetChannelsAsync) },
        { "POST", "/delivery/channels/Test/pause", "{}", nameof(IDeliveryCommands.PauseChannelAsync) },
        { "POST", "/delivery/channels/Test/resume", "{}", nameof(IDeliveryCommands.ResumeChannelAsync) },
        { "GET", "/delivery/traffic", null, nameof(IDeliveryQueries.GetTrafficAsync) },
        { "GET", "/delivery/inbox", null, nameof(IDeliveryQueries.GetReceivedMessagesAsync) },
        { "POST", "/delivery/inbox/retry", """{"status":"Failed"}""", nameof(IDeliveryCommands.RetryReceivedAsync) },
        { "POST", "/delivery/inbox/cancel", """{"status":"Pending"}""", nameof(IDeliveryCommands.CancelReceivedAsync) },
        { "GET", "/delivery/outbox", null, nameof(IDeliveryQueries.GetOutgoingMessagesAsync) },
        { "GET", "/delivery/outbox/7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31", null, nameof(IDeliveryQueries.GetOutgoingMessageAsync) },
        { "POST", "/delivery/outbox/retry", """{"channel":"Test"}""", nameof(IDeliveryCommands.RetryOutgoingAsync) },
        { "POST", "/delivery/outbox/cancel", """{"channel":"Test"}""", nameof(IDeliveryCommands.CancelOutgoingAsync) },
        { "POST", "/delivery/purge", """{"finishedBeforeUtc":"2030-01-01T00:00:00Z","maxCount":10}""", nameof(IDeliveryCommands.PurgeAsync) },
        { "DELETE", "/delivery/test-data", null, nameof(IDeliveryCommands.DeleteTestDataAsync) },
        { "GET", "/delivery/inbox/7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31/content", null, nameof(IDeliveryQueries.GetReceivedContentAsync) },
        { "GET", "/delivery/outbox/7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31/content", null, nameof(IDeliveryQueries.GetOutgoingContentAsync) },
    };

    [Theory]
    [MemberData(nameof(RouteRows))]
    public async Task Route_Request_CallsTheMatchingMethodOneTime(string method, string path, string? body, string expected)
    {
        // Act
        await _host.Client.SendAsync(RequestOf(method, path, body), Ct);

        // Assert
        Assert.Equal([expected], _host.Calls.Select(static call => call.GetMethodInfo().Name));
    }

    [Fact]
    public async Task GetOutgoingMessages_EachQueryParameter_GivesTheMatchingQuery()
    {
        // Arrange
        Guid[] ids = [Guid.NewGuid(), Guid.NewGuid()];
        var source = Guid.NewGuid();
        var after = new MessageCursor(_time.AddTicks(1234567), _id);
        var path = $"/delivery/outbox?ids={ids[0]}&ids={ids[1]}&status=Failed&messageType=OrderShipped&channel=Email&targetKind=User"
            + $"&targetId=user%201&sourceMessageId={source}&createdFromUtc=2030-01-01T00:00:00Z&createdToUtc=2030-01-02T00:00:00Z"
            + "&dueBeforeUtc=2030-01-01T09:00:00Z&includeTest=true&limit=10&after=2030-01-01T10:00:00.1234567Z_7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31";
        var expected = new OutboxQuery
        {
            Ids = null,
            Status = DeliveryStatus.Failed,
            Type = new MessageType("OrderShipped"),
            Channel = new ChannelId("Email"),
            Target = new DeliveryTarget(DeliveryTargetKind.User, "user 1"),
            SourceMessageId = source,
            CreatedFromUtc = _time.AddHours(-10),
            CreatedToUtc = _time.AddHours(14),
            DueBeforeUtc = _time.AddHours(-1),
            IncludeTest = true,
            Limit = 10,
            After = after,
        };

        // Act
        await _host.Client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        // Assert
        await _host.Queries.Received(1).GetOutgoingMessagesAsync(
            Arg.Is<OutboxQuery>(query => SameQuery(query, expected, ids)), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("/delivery/outbox?targetKind=Tenant")]
    [InlineData("/delivery/outbox?targetKind=Tenant&targetId=")]
    public async Task GetOutgoingMessages_TenantTargetWithNoId_GivesTheQueryOfTheTenantTarget(string path)
    {
        // Act
        await _host.Client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        // Assert
        await _host.Queries.Received(1).GetOutgoingMessagesAsync(
            new OutboxQuery { Target = new DeliveryTarget(DeliveryTargetKind.Tenant, "") }, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("/delivery/outbox?targetKind=Addresses", "")]
    [InlineData("/delivery/outbox?targetKind=Addresses&targetId=", "")]
    [InlineData("/delivery/outbox?targetKind=Addresses&targetId=100", "100")]
    public async Task GetOutgoingMessages_AddressTargetWithOrWithNoId_GivesTheQueryOfThatTarget_D352(string path, string id)
    {
        // Act
        await _host.Client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        // Assert
        await _host.Queries.Received(1).GetOutgoingMessagesAsync(
            new OutboxQuery { Target = new DeliveryTarget(DeliveryTargetKind.Addresses, id) }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetReceivedMessages_EachQueryParameter_GivesTheMatchingQuery()
    {
        // Arrange
        var id = Guid.NewGuid();
        var path = $"/delivery/inbox?ids={id}&status=Pending&messageType=OrderShipped&createdFromUtc=2030-01-01T00:00:00Z"
            + "&createdToUtc=2030-01-02T00:00:00Z&dueBeforeUtc=2030-01-01T09:00:00Z&includeTest=false&limit=500";
        var expected = new InboxQuery
        {
            Ids = null,
            Status = DeliveryStatus.Pending,
            Type = new MessageType("OrderShipped"),
            CreatedFromUtc = _time.AddHours(-10),
            CreatedToUtc = _time.AddHours(14),
            DueBeforeUtc = _time.AddHours(-1),
            IncludeTest = false,
            Limit = 500,
        };

        // Act
        await _host.Client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        // Assert
        await _host.Queries.Received(1).GetReceivedMessagesAsync(
            Arg.Is<InboxQuery>(query => SameQuery(query, expected, new[] { id })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetTraffic_QueryParameters_GivesTheMatchingQuery()
    {
        // Act
        await _host.Client.GetAsync(
            new Uri("/delivery/traffic?createdFromUtc=2030-01-01T00:00:00Z&createdToUtc=2030-01-02T00:00:00Z&status=Cancelled&includeTest=true", UriKind.Relative), Ct);

        // Assert
        await _host.Queries.Received(1).GetTrafficAsync(
            new TrafficQuery
            {
                CreatedFromUtc = _time.AddHours(-10),
                CreatedToUtc = _time.AddHours(14),
                Status = DeliveryStatus.Cancelled,
                IncludeTest = true,
            }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Pause_Note_CallsThePauseWithTheChannelAndTheNote()
    {
        // Arrange
        const string channel = "Email";
        const string note = "SES outage, ticket 42";
        const string body = $$"""{"note":"{{note}}"}""";
        _host.Commands.PauseChannelAsync(default, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(null));

        // Act
        var response = await _host.Client.SendAsync(RequestOf("POST", $"/delivery/channels/{channel}/pause", body), Ct);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await _host.Commands.Received(1).PauseChannelAsync(new ChannelId(channel), note, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Purge_Body_CallsThePurgeAndGivesTheCounts_D608()
    {
        // Arrange
        _host.Commands.PurgeAsync(default, default, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<DeletedMessages>.ForValue(new DeletedMessages(3, 4, 2, 5))));

        // Act
        var response = await _host.Client.SendAsync(
            RequestOf("POST", "/delivery/purge", """{"finishedBeforeUtc":"2030-01-01T10:00:00Z","maxCount":100}"""), Ct);

        // Assert
        await _host.Commands.Received(1).PurgeAsync(_time, 100, Arg.Any<CancellationToken>());
        Assert.Equal("""{"inboxMessages":3,"outboxMessages":4,"attachmentDays":2,"staticVersions":5}""", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task RetryOutgoing_Body_CallsTheRetryWithTheFiltersAndGivesTheCounts()
    {
        // Arrange
        const string channel = "Email";
        const string userId = "1";
        const int matched = 5;
        const int changed = 4;
        _host.Commands.RetryOutgoingAsync(default!, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<DeliveryActionResult>.ForValue(new DeliveryActionResult(matched, changed))));
        const string body =
            $$"""{"status":"Failed","channel":"{{channel}}","targetKind":"User","targetId":"{{userId}}","createdFromUtc":"2030-01-01T00:00:00Z","includeTest":true}""";

        // Act
        var response = await _host.Client.SendAsync(RequestOf("POST", "/delivery/outbox/retry", body), Ct);

        // Assert
        await _host.Commands.Received(1).RetryOutgoingAsync(
            new OutboxQuery
            {
                Status = DeliveryStatus.Failed,
                Channel = new ChannelId(channel),
                Target = new DeliveryTarget(DeliveryTargetKind.User, userId),
                CreatedFromUtc = _time.AddHours(-10),
                IncludeTest = true,
            },
            Arg.Any<CancellationToken>());
        Assert.Equal($$"""{"matched":{{matched}},"changed":{{changed}}}""", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task CancelOutgoing_BodyWithATenantTargetAndNoId_CallsTheCancelWithTheTenantTarget()
    {
        // Arrange
        _host.Commands.CancelOutgoingAsync(default!, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<DeliveryActionResult>.ForValue(new DeliveryActionResult(1, 1))));

        // Act
        await _host.Client.SendAsync(RequestOf("POST", "/delivery/outbox/cancel", """{"targetKind":"Tenant"}"""), Ct);

        // Assert
        await _host.Commands.Received(1).CancelOutgoingAsync(
            new OutboxQuery { Target = new DeliveryTarget(DeliveryTargetKind.Tenant, "") }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetOutgoingMessages_Page_GivesItemsAndANextCursorThatReadsBackAsTheSameCursor()
    {
        // Arrange
        var cursor = new MessageCursor(_time.AddTicks(1), _id);
        var summary = OutgoingMessageSummary.Of(TestMessages.AnOutgoingMessage(id: _id, flags: MessageFlags.Test));
        _host.Queries.GetOutgoingMessagesAsync(default!, Ct).ReturnsForAnyArgs(ValueTask.FromResult(
            FailureOr<MessagePage<OutgoingMessageSummary>>.ForValue(new MessagePage<OutgoingMessageSummary>([summary], cursor))));
        using var first = JsonDocument.Parse(await _host.Client.GetStringAsync(new Uri("/delivery/outbox?limit=1", UriKind.Relative), Ct));
        var next = first.RootElement.GetProperty("next").GetString();

        // Act
        await _host.Client.GetAsync(new Uri($"/delivery/outbox?limit=1&after={next}", UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            ("2030-01-01T10:00:00.0000001Z_7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31", _id.ToString(), "Test", "User"),
            (next, ItemOf(first).GetProperty("delivery").GetProperty("id").GetString(), ItemOf(first).GetProperty("flags").GetString(),
                ItemOf(first).GetProperty("target").GetProperty("kind").GetString()));
        await _host.Queries.Received(1).GetOutgoingMessagesAsync(Arg.Is<OutboxQuery>(query => query.After == cursor), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetOutgoingMessage_Detail_WritesTheSummaryTheTraceAndTheTriesWithNoEnvelope()
    {
        // Arrange
        const string address = "client1@example.com";
        var trace = new TestTrace("rule 7");
        var message = TestMessages.AnOutgoingMessage(new TestEnvelope(address), id: _id, trace: trace);
        var detail = new OutgoingMessageDetail(
            OutgoingMessageSummary.Of(message), JsonSerializer.Serialize(trace, TestJsonContext.Default.TestTrace),
            [PublishTry.Cancel(_id, 1, _time)]);
        _host.Queries.GetOutgoingMessageAsync(_id, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<OutgoingMessageDetail>.ForValue(detail)));

        // Act
        var text = await _host.Client.GetStringAsync(new Uri($"/delivery/outbox/{_id}", UriKind.Relative), Ct);

        // Assert
        using var json = JsonDocument.Parse(text);
        Assert.Equal(
            (message.Channel.Name, trace.Reason, "Cancelled", false),
            (json.RootElement.GetProperty("summary").GetProperty("channel").GetString(),
                json.RootElement.GetProperty("trace").GetProperty("reason").GetString(),
                json.RootElement.GetProperty("tries")[0].GetProperty("outcome").GetString(),
                text.Contains(address, StringComparison.Ordinal)));
        await _host.Queries.Received(1).GetOutgoingMessageAsync(_id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetOutgoingContent_TestMessage_WritesTheJsonTextOfMsgHatchJsonAsTheBody()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage(new TestEnvelope("client1@example.com"), id: _id, flags: MessageFlags.Test);
        var expected = Encoding.UTF8.GetString(_host.Services.GetRequiredService<MsgHatchJson>().Serialize(message).Value);
        _host.Queries.GetOutgoingContentAsync(_id, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<MessageContent>.ForValue(new MessageContent(_id, expected))));

        // Act
        var response = await _host.Client.GetAsync(new Uri($"/delivery/outbox/{_id}/content", UriKind.Relative), Ct);

        // Assert
        Assert.Equal(
            (expected, "application/json"),
            (await response.Content.ReadAsStringAsync(Ct), response.Content.Headers.ContentType?.MediaType));
        await _host.Queries.Received(1).GetOutgoingContentAsync(_id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetReceivedContent_Message_WritesTheJsonTextOfMsgHatchJsonAsTheBody()
    {
        // Arrange
        var message = TestMessages.AReceivedMessage(new TestEvent("Ősz-űr"), delivery: TestMessages.ADeliveryState(_id));
        var expected = Encoding.UTF8.GetString(_host.Services.GetRequiredService<MsgHatchJson>().Serialize(message).Value);
        _host.Queries.GetReceivedContentAsync(_id, Ct)
            .ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<MessageContent>.ForValue(new MessageContent(_id, expected))));

        // Act
        var text = await _host.Client.GetStringAsync(new Uri($"/delivery/inbox/{_id}/content", UriKind.Relative), Ct);

        // Assert
        Assert.Equal(expected, text);
        await _host.Queries.Received(1).GetReceivedContentAsync(_id, Arg.Any<CancellationToken>());
    }

    private static bool SameQuery(OutboxQuery query, OutboxQuery expected, Guid[] ids) =>
        query with { Ids = null } == expected && query.Ids!.SequenceEqual(ids);

    private static bool SameQuery(InboxQuery query, InboxQuery expected, Guid[] ids) =>
        query with { Ids = null } == expected && query.Ids!.SequenceEqual(ids);

    private static JsonElement ItemOf(JsonDocument page) => page.RootElement.GetProperty("items")[0];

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

    private static async Task<int?> ErrorCodeOf(HttpResponseMessage response) => (await ProblemOf(response)).ErrorCode;

    private static (string Status, string? Title, int? ErrorCode) StatusTitleAndCodeOf((string Status, string? Title, string? Detail, int? ErrorCode) problem) =>
        (problem.Status, problem.Title, problem.ErrorCode);

    private static HttpRequestMessage RequestOf(string method, string path, string? body) =>
        new(new HttpMethod(method), new Uri(path, UriKind.Relative))
        {
            Content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json"),
        };
}
