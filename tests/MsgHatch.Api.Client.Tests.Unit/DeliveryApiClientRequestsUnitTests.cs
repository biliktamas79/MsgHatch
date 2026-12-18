using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MsgHatch.Api.Client.DependencyInjection;
using MsgHatch.Api.Client.Tests.Unit.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Api.Client.Tests.Unit;

/// <summary>
/// The requests and the failures of the HTTP delivery queries and commands on a stub handler (D233, D292, D294): the tenant of
/// a key as <c>tenantId</c>, no <c>tenantId</c> for the global commands, the rules before a call, the error of a network
/// failure and of a rejected token, the text of a content, and a response that the contract does not allow.
/// </summary>
public sealed class DeliveryApiClientRequestsUnitTests
{
    private static readonly Guid _id = new("7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31");
    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));
    private static readonly DateTime _time = TestHost.Start.UtcDateTime;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<HttpStatusCode> RejectedRows => [HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden];

    public static TheoryData<string> RuleRows =>
    [
        "traffic created from at created to", "inbox limit 0", "outbox ids 1001", "inbox retry with no filter", "outbox cancel with no filter",
        "pause note 501", "pause of a tenant", "resume of a tenant", "delete test data of a tenant", "purge max count 0", "purge max count 10001",
        "purge of a tenant", "attachment position -1",
    ];

    public static TheoryData<string, string> NotAllowedPageRows => new()
    {
        { "a next cursor that does not parse", """{"items":[],"next":"2030-01-01_x"}""" },
        { "no items", """{"items":null,"next":null}""" },
        { "a null item", """{"items":[null],"next":null}""" },
        { "the JSON null", "null" },
    };

    [Fact]
    public async Task QueriesAndBulkActions_KeyOfATenant_SendTheTenantAsTenantId()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, "{}");
        await using var provider = AProvider(handler);
        await using var scope = provider.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredKeyedService<IDeliveryQueries>(_t1);
        var commands = scope.ServiceProvider.GetRequiredKeyedService<IDeliveryCommands>(_t1);
        var failed = new OutboxQuery { Status = DeliveryStatus.Failed };

        // Act
        await queries.GetChannelsAsync(Ct);
        await queries.GetTrafficAsync(new TrafficQuery(), Ct);
        await queries.GetReceivedMessagesAsync(new InboxQuery(), Ct);
        await queries.GetOutgoingMessagesAsync(new OutboxQuery(), Ct);
        await queries.GetOutgoingMessageAsync(_id, Ct);
        await queries.GetReceivedContentAsync(_id, Ct);
        await queries.GetOutgoingContentAsync(_id, Ct);
        await commands.RetryReceivedAsync(new InboxQuery { Status = DeliveryStatus.Failed }, Ct);
        await commands.CancelReceivedAsync(new InboxQuery { Status = DeliveryStatus.Pending }, Ct);
        await commands.RetryOutgoingAsync(failed, Ct);
        await commands.CancelOutgoingAsync(failed, Ct);

        // Assert
        Assert.Equal(
            [
                "/delivery/channels?tenantId=t1",
                "/delivery/traffic?includeTest=false&tenantId=t1",
                "/delivery/inbox?includeTest=false&limit=50&tenantId=t1",
                "/delivery/outbox?includeTest=false&limit=50&tenantId=t1",
                $"/delivery/outbox/{_id}?tenantId=t1",
                $"/delivery/inbox/{_id}/content?tenantId=t1",
                $"/delivery/outbox/{_id}/content?tenantId=t1",
                "/delivery/inbox/retry?tenantId=t1",
                "/delivery/inbox/cancel?tenantId=t1",
                "/delivery/outbox/retry?tenantId=t1",
                "/delivery/outbox/cancel?tenantId=t1",
            ],
            handler.Uris.Select(static uri => uri.PathAndQuery));
    }

    [Fact]
    public async Task Queries_TimesOfTheQuery_SendTheQueryNamesWithUtc_D379()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, "{}");
        await using var provider = AProvider(handler);
        await using var scope = provider.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<IDeliveryQueries>();
        var to = _time.AddDays(1);
        var due = _time.AddHours(9);

        // Act
        await queries.GetTrafficAsync(new TrafficQuery { CreatedFromUtc = _time, CreatedToUtc = to }, Ct);
        await queries.GetReceivedMessagesAsync(new InboxQuery { CreatedFromUtc = _time, CreatedToUtc = to, DueBeforeUtc = due }, Ct);
        await queries.GetOutgoingMessagesAsync(new OutboxQuery { CreatedFromUtc = _time, CreatedToUtc = to, DueBeforeUtc = due }, Ct);

        // Assert
        Assert.Equal(
            [
                "/delivery/traffic?createdFromUtc=2030-01-01T00%3A00%3A00.0000000Z&createdToUtc=2030-01-02T00%3A00%3A00.0000000Z&includeTest=false",
                "/delivery/inbox?createdFromUtc=2030-01-01T00%3A00%3A00.0000000Z&createdToUtc=2030-01-02T00%3A00%3A00.0000000Z"
                    + "&dueBeforeUtc=2030-01-01T09%3A00%3A00.0000000Z&includeTest=false&limit=50",
                "/delivery/outbox?createdFromUtc=2030-01-01T00%3A00%3A00.0000000Z&createdToUtc=2030-01-02T00%3A00%3A00.0000000Z"
                    + "&dueBeforeUtc=2030-01-01T09%3A00%3A00.0000000Z&includeTest=false&limit=50",
            ],
            handler.Uris.Select(static uri => uri.PathAndQuery));
    }

    [Fact]
    public async Task Queries_KeyOfNoTenant_SendNoTenantId()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, "[]");
        await using var provider = AProvider(handler);
        await using var scope = provider.CreateAsyncScope();

        // Act
        await scope.ServiceProvider.GetRequiredService<IDeliveryQueries>().GetChannelsAsync(Ct);

        // Assert
        Assert.Equal(["/delivery/channels"], handler.Uris.Select(static uri => uri.PathAndQuery));
    }

    [Fact]
    public async Task GlobalCommands_KeyOfNoTenant_SendNoTenantId()
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, """{"inboxMessages":0,"outboxMessages":0}""");
        await using var provider = AProvider(handler);
        await using var scope = provider.CreateAsyncScope();
        var commands = scope.ServiceProvider.GetRequiredService<IDeliveryCommands>();

        // Act
        await commands.PauseChannelAsync(TestChannel.Id, "note", Ct);
        await commands.ResumeChannelAsync(TestChannel.Id, Ct);
        await commands.DeleteTestDataAsync(Ct);
        await commands.PurgeAsync(_time, 10, Ct);

        // Assert
        Assert.Equal(
            ["/delivery/channels/Test/pause", "/delivery/channels/Test/resume", "/delivery/test-data", "/delivery/purge"],
            handler.Uris.Select(static uri => uri.PathAndQuery));
    }

    [Theory]
    [MemberData(nameof(RuleRows))]
    public async Task Request_BreaksARule_GivesValidationFailedAndSendsNoRequest(string row)
    {
        // Arrange
        var handler = new StubHandler(HttpStatusCode.OK, "{}");
        await using var provider = AProvider(handler);
        await using var scope = provider.CreateAsyncScope();
        var (queries, commands) = (scope.ServiceProvider.GetRequiredService<IDeliveryQueries>(), scope.ServiceProvider.GetRequiredService<IDeliveryCommands>());
        var tenant = scope.ServiceProvider.GetRequiredKeyedService<IDeliveryCommands>(_t1);

        // Act
        var error = row switch
        {
            "traffic created from at created to" => (await queries.GetTrafficAsync(new TrafficQuery { CreatedFromUtc = _time, CreatedToUtc = _time }, Ct)).Failure,
            "inbox limit 0" => (await queries.GetReceivedMessagesAsync(new InboxQuery { Limit = 0 }, Ct)).Failure,
            "outbox ids 1001" => (await queries.GetOutgoingMessagesAsync(new OutboxQuery { Ids = DeliveryTestServices.Ids(1001) }, Ct)).Failure,
            "inbox retry with no filter" => (await commands.RetryReceivedAsync(new InboxQuery { IncludeTest = true }, Ct)).Failure,
            "outbox cancel with no filter" => (await commands.CancelOutgoingAsync(new OutboxQuery { Limit = 10 }, Ct)).Failure,
            "pause note 501" => await commands.PauseChannelAsync(TestChannel.Id, new string('n', 501), Ct),
            "pause of a tenant" => await tenant.PauseChannelAsync(TestChannel.Id, note: null, Ct),
            "resume of a tenant" => await tenant.ResumeChannelAsync(TestChannel.Id, Ct),
            "delete test data of a tenant" => (await tenant.DeleteTestDataAsync(Ct)).Failure,
            "purge max count 0" => (await commands.PurgeAsync(_time, 0, Ct)).Failure,
            "purge max count 10001" => (await commands.PurgeAsync(_time, 10_001, Ct)).Failure, // D484: the limit is 10,000
            "attachment position -1" => (await queries.GetOutgoingAttachmentAsync(Guid.NewGuid(), -1, Ct)).Failure,
            _ => (await tenant.PurgeAsync(_time, 10, Ct)).Failure,
        };

        // Assert
        Assert.Equal((row, FailureTypes.ValidationFailed.Code, 0), (row, error?.Type.Code, handler.Uris.Count));
    }

    [Theory]
    [InlineData("no Content-Disposition", null, "application/pdf")]
    [InlineData("no Content-Type", "attachment; filename=terms.pdf", null)]
    public async Task GetOutgoingAttachmentAsync_ResponseWithNoNameOrNoContentType_GivesSerializationFailedAndDisposesTheResponse_D617(string row, string? disposition, string? contentType)
    {
        // Arrange
        var handler = new AttachmentHandler(disposition, contentType);
        await using var provider = AProvider(handler);
        await using var scope = provider.CreateAsyncScope();
        var id = Guid.Parse("7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31");

        // Act
        var attachment = await scope.ServiceProvider.GetRequiredKeyedService<IDeliveryQueries>(_t1).GetOutgoingAttachmentAsync(id, 2, Ct);

        // Assert
        Assert.Equal(
            (row, FailureTypes.SerializationFailed, "/delivery/outbox/7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31/attachments/2?tenantId=t1", true),
            (row, attachment.Failure?.Type, Assert.Single(handler.Uris).PathAndQuery, handler.Body.Disposed));
    }

    [Fact]
    public async Task GetOutgoingAttachmentAsync_File_GivesTheBytesOfTheResponseThatStaysOpen_D617()
    {
        // Arrange
        var handler = new AttachmentHandler("attachment; filename=terms.pdf", "application/pdf");
        await using var provider = AProvider(handler);
        await using var scope = provider.CreateAsyncScope();

        // Act
        var attachment = await scope.ServiceProvider.GetRequiredKeyedService<IDeliveryQueries>(_t1).GetOutgoingAttachmentAsync(Guid.NewGuid(), 0, Ct);

        // Assert
        await using var content = attachment.Value.Content;
        var open = !handler.Body.Disposed;
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, Ct);
        Assert.Equal((true, "terms.pdf", "application/pdf", "0102"), (open, attachment.Value.FileName, attachment.Value.ContentType, Convert.ToHexString(copy.ToArray())));
    }

    [Fact]
    public async Task GetOutgoingAttachmentAsync_SyncReadsOfTheContent_GiveTheBytesInTheirOrder_D617()
    {
        // Arrange
        await using var provider = AProvider(new AttachmentHandler("attachment; filename=terms.pdf", "application/pdf"));
        await using var scope = provider.CreateAsyncScope();
        var attachment = await scope.ServiceProvider.GetRequiredKeyedService<IDeliveryQueries>(_t1).GetOutgoingAttachmentAsync(_id, 0, Ct);
        await using var content = attachment.Value.Content;
        var buffer = new byte[2];

        // Act
        var first = content.Read(buffer, 0, 1);
        var second = content.Read(buffer.AsSpan(1));

        // Assert
        Assert.Equal((1, 1, "0102"), (first, second, Convert.ToHexString(buffer)));
    }

    [Fact]
    public async Task GetOutgoingAttachmentAsync_Content_IsReadOnlyWithNoSeek_D617()
    {
        // Arrange
        await using var provider = AProvider(new AttachmentHandler("attachment; filename=terms.pdf", "application/pdf"));
        await using var scope = provider.CreateAsyncScope();
        var attachment = await scope.ServiceProvider.GetRequiredKeyedService<IDeliveryQueries>(_t1).GetOutgoingAttachmentAsync(_id, 0, Ct);
        await using var content = attachment.Value.Content;

        // Act
        Type?[] errors =
        [
            Record.Exception(() => content.Length)?.GetType(),
            Record.Exception(() => content.Position)?.GetType(),
            Record.Exception(() => content.Position = 1)?.GetType(),
            Record.Exception(() => content.Seek(0, SeekOrigin.Begin))?.GetType(),
            Record.Exception(() => content.SetLength(1))?.GetType(),
            Record.Exception(() => content.Write([1], 0, 1))?.GetType(),
            Record.Exception(content.Flush)?.GetType(),
        ];

        // Assert
        Assert.Equal(
            (true, false, false, "NotSupportedException,NotSupportedException,NotSupportedException,NotSupportedException,NotSupportedException,NotSupportedException,none"),
            (content.CanRead, content.CanSeek, content.CanWrite, string.Join(",", errors.Select(static error => error?.Name ?? "none"))));
    }

    [Fact]
    public async Task GetOutgoingAttachmentAsync_DisposeOfTheContent_DisposesTheResponse_D617()
    {
        // Arrange
        var handler = new AttachmentHandler("attachment; filename=terms.pdf", "application/pdf");
        await using var provider = AProvider(handler);
        await using var scope = provider.CreateAsyncScope();
        var attachment = await scope.ServiceProvider.GetRequiredKeyedService<IDeliveryQueries>(_t1).GetOutgoingAttachmentAsync(Guid.NewGuid(), 0, Ct);

        // Act
        await attachment.Value.Content.DisposeAsync();

        // Assert
        Assert.True(handler.Body.Disposed);
    }

    [Fact]
    public async Task QueriesAndCommands_NetworkError_GiveUnavailableWithTheException()
    {
        // Arrange
        var exception = new HttpRequestException(HttpRequestError.ConnectionError);
        await using var provider = AProvider(new StubHandler(HttpStatusCode.OK, "{}", exception));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var channels = await scope.ServiceProvider.GetRequiredService<IDeliveryQueries>().GetChannelsAsync(Ct);
        var resume = await scope.ServiceProvider.GetRequiredService<IDeliveryCommands>().ResumeChannelAsync(TestChannel.Id, Ct);
        var download = await scope.ServiceProvider.GetRequiredService<IDeliveryQueries>().GetOutgoingAttachmentAsync(_id, 0, Ct);

        // Assert
        Assert.Equal(
            (FailureTypes.Unavailable, exception, FailureTypes.Unavailable, FailureTypes.Unavailable, exception),
            (channels.Failure?.Type, channels.Failure?.Exception, resume?.Type, download.Failure?.Type, download.Failure?.Exception));
    }

    [Theory]
    [MemberData(nameof(RejectedRows))]
    public async Task QueriesAndCommands_TokenThatTheHostRejects_GiveRejected(HttpStatusCode status)
    {
        // Arrange
        await using var provider = AProvider(new StubHandler(status, $$"""{"title":"{{status}}","status":{{(int)status}}}"""));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var content = await scope.ServiceProvider.GetRequiredService<IDeliveryQueries>().GetOutgoingContentAsync(_id, Ct);
        var purge = await scope.ServiceProvider.GetRequiredService<IDeliveryCommands>().PurgeAsync(_time, 10, Ct);
        var download = await scope.ServiceProvider.GetRequiredService<IDeliveryQueries>().GetOutgoingAttachmentAsync(_id, 0, Ct);

        // Assert
        Assert.Equal((FailureTypes.Rejected, FailureTypes.Rejected, FailureTypes.Rejected), (content.Failure?.Type, purge.Failure?.Type, download.Failure?.Type));
    }

    [Fact]
    public async Task GetReceivedContentAsync_Body_GivesTheTextOfTheBodyAsItIs()
    {
        // Arrange
        const string json = """{ "schemaVersion": 1, "event": { "text": "Ősz-űr" } }""";
        await using var provider = AProvider(new StubHandler(HttpStatusCode.OK, json));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var content = await scope.ServiceProvider.GetRequiredService<IDeliveryQueries>().GetReceivedContentAsync(_id, Ct);

        // Assert
        Assert.Equal(new MessageContent(_id, json), content.Value);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    public async Task GetOutgoingContentAsync_BodyThatIsNotAJsonObject_GivesSerializationFailed(string json)
    {
        // Arrange
        await using var provider = AProvider(new StubHandler(HttpStatusCode.OK, json));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var content = await scope.ServiceProvider.GetRequiredService<IDeliveryQueries>().GetOutgoingContentAsync(_id, Ct);

        // Assert
        Assert.Equal((json, FailureTypes.SerializationFailed), (json, content.Failure?.Type));
    }

    [Theory]
    [MemberData(nameof(NotAllowedPageRows))]
    public async Task GetOutgoingMessagesAsync_PageThatTheContractDoesNotAllow_GivesSerializationFailed(string row, string json)
    {
        // Arrange
        await using var provider = AProvider(new StubHandler(HttpStatusCode.OK, json));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var page = await scope.ServiceProvider.GetRequiredService<IDeliveryQueries>().GetOutgoingMessagesAsync(new OutboxQuery(), Ct);

        // Assert
        Assert.Equal((row, FailureTypes.SerializationFailed), (row, page.Failure?.Type));
    }

    [Fact]
    public async Task GetOutgoingMessagesAsync_ResponseWithAnUnknownStatus_GivesTheMessageWithTheStatusMinus1()
    {
        // Arrange
        const string json =
            """{"items":[{"delivery":{"id":"7d2e4b1a-5c3f-5a9e-8b10-4f6a2d9c0e31","status":"Archived","tryCount":1,"maxTryCount":8,"createdAtUtc":"2030-01-01T00:00:00Z","lastTryAtUtc":null,"nextTryAtUtc":"2030-01-01T00:00:00Z","leaseUntilUtc":null,"expiresAtUtc":null,"lastError":null,"claimCount":0},"sourceMessageId":"0b6c1e2f-3a4d-4e5f-8a9b-0c1d2e3f4a5b","tenant":null,"type":"OrderShipped","channel":"Email","target":{"kind":"User","id":"1"},"contentType":"Email:OrderShippedEmail","contentVersion":1,"flags":"None"}],"next":null}"""; // DeliveryStatus has no Archived
        await using var provider = AProvider(new StubHandler(HttpStatusCode.OK, json));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var page = await scope.ServiceProvider.GetRequiredService<IDeliveryQueries>().GetOutgoingMessagesAsync(new OutboxQuery(), Ct);

        // Assert
        Assert.Equal((_id, (DeliveryStatus)(-1)), (page.Value.Items[0].Delivery.Id, page.Value.Items[0].Delivery.Status));
    }

    private static ServiceProvider AProvider(HttpMessageHandler handler) =>
        TestHost.CreateServices().AddMsgHatch(static o => o.Roles = MsgHatchRoles.None)
            .UseDeliveryApiClient(HttpRegistryHost.BaseAddress, http => http.ConfigurePrimaryHttpMessageHandler(() => handler)).Services.Build();

    [Theory]
    [InlineData("""{"inboxMessages":3,"outboxMessages":4,"attachmentDays":2,"staticVersions":5}""", 5)]
    [InlineData("""{"inboxMessages":3,"outboxMessages":4,"attachmentDays":2}""", 0)] // a server of an earlier version
    public async Task PurgeAsync_ResponseWithTheCountsOfTheFiles_GivesThemInTheDeletedMessages_D616(string json, int staticVersions)
    {
        // Arrange
        await using var provider = AProvider(new StubHandler(HttpStatusCode.OK, json));
        await using var scope = provider.CreateAsyncScope();

        // Act
        var deleted = await scope.ServiceProvider.GetRequiredService<IDeliveryCommands>().PurgeAsync(_time, 10, Ct);

        // Assert
        Assert.Equal(new DeletedMessages(3, 4, 2, staticVersions), deleted.Value);
    }

    /// <summary>A primary HTTP handler that gives the bytes of a file with an optional Content-Disposition and Content-Type.</summary>
    private sealed class AttachmentHandler(string? disposition, string? contentType) : HttpMessageHandler
    {
        public List<Uri> Uris { get; } = [];

        public TrackedStream Body { get; } = new([1, 2]);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uris.Add(request.RequestUri!);
            var content = new StreamContent(Body);
            content.Headers.TryAddWithoutValidation("Content-Disposition", disposition);
            content.Headers.TryAddWithoutValidation("Content-Type", contentType);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    /// <summary>The body of a response, which records its dispose.</summary>
    private sealed class TrackedStream(byte[] bytes) : MemoryStream(bytes)
    {
        public bool Disposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
