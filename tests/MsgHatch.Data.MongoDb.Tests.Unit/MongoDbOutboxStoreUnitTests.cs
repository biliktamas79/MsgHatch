using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Data.MongoDb.Tests.Unit;

/// <summary>
/// The decisions of <see cref="MongoDbOutboxStore"/> that need no server (D330), on a database of test doubles: the
/// filters that only the outbox has, the guards of an add, the counts of each channel, and the state documents of a
/// channel (D106, D277). The filters that the inbox shares are in <see cref="MongoDbInboxStoreUnitTests"/>.
/// </summary>
public sealed class MongoDbOutboxStoreUnitTests
{
    private const string _outbox = "MsgHatchOutbox";

    private const string _states = "MsgHatchChannelState";

    private const string _downDocument =
        "{ channel: 'Email', version: 1, kind: 'Down', sinceUtc: { d: ISODate('2030-01-01T00:00:00Z'), t: NumberLong('640290528000000000') }, "
        + "previousKind: null, previousDurationMs: null, reason: 'Errors', "
        + "nextCheckAtUtc: { d: ISODate('2030-01-02T00:00:00Z'), t: NumberLong('640291392000000000') }, errorCode: 503, errorName: 'Unavailable', note: 'note' }";

    private const string _upDocument =
        "{ channel: 'Email', version: 2, kind: 'Up', sinceUtc: { d: ISODate('2030-01-02T00:00:00Z'), t: NumberLong('640291392000000000') }, "
        + "previousKind: 'Down', previousDurationMs: NumberLong('86400000'), reason: null, nextCheckAtUtc: null, errorCode: null, errorName: null, note: null }";

    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));

    private static readonly ChannelId _email = new("Email");

    private static readonly DateTime _from = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly DateTime _to = new(2030, 1, 2, 0, 0, 0, DateTimeKind.Utc);

    private static readonly DateTime _finishedAtUtc = new(2030, 1, 1, 0, 0, 5, DateTimeKind.Utc);

    private static readonly BsonDocument _finishedAtDocument =
        BsonDocument.Parse("{ d: ISODate('2030-01-01T00:00:05Z'), t: NumberLong('640290528050000000') }");

    private readonly DoubledDatabase _database = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, OutboxQuery, string> QueryFilterRows => new()
    {
        { "a channel", new OutboxQuery { Channel = new ChannelId("Email") }, "{ tenant: 't1', flags: { $bitsAllClear: NumberLong(1) }, channel: 'Email' }" },
        {
            "a target", new OutboxQuery { Target = new DeliveryTarget(DeliveryTargetKind.User, "u1") },
            "{ tenant: 't1', flags: { $bitsAllClear: NumberLong(1) }, 'target.kind': 'User', 'target.id': 'u1' }"
        },
        {
            "a source message", new OutboxQuery { SourceMessageId = new Guid("11111111-1111-1111-1111-111111111111") },
            "{ tenant: 't1', flags: { $bitsAllClear: NumberLong(1) }, sourceMessageId: '11111111-1111-1111-1111-111111111111' }"
        },
        { "a message type", new OutboxQuery { Type = new MessageType("TestEvent") }, "{ tenant: 't1', flags: { $bitsAllClear: NumberLong(1) }, type: 'TestEvent' }" },
    };

    public static TheoryData<string, PublishOutcome, DateTime?, string, BsonValue> RecordedFinishTimeRows => new()
    {
        { "success", PublishOutcome.Succeeded, null, "Done", _finishedAtDocument },
        { "transient error with a next try", PublishOutcome.TransientError, new DateTime(2030, 1, 1, 0, 1, 0, DateTimeKind.Utc), "Pending", BsonNull.Value },
        { "transient error with no next try", PublishOutcome.TransientError, null, "Failed", _finishedAtDocument },
        { "permanent error", PublishOutcome.PermanentError, null, "Failed", _finishedAtDocument },
    };

    [Theory]
    [MemberData(nameof(QueryFilterRows))]
    public async Task QueryAsync_FilterOfTheOutbox_FindsWithTheFilterOfTheRow(string row, OutboxQuery query, string expected)
    {
        // Act
        await Store().For(_t1).QueryAsync(query, Ct);

        // Assert
        var find = Assert.Single(_database.FindsOf(_outbox));
        Assert.Equal((row, BsonDocument.Parse(expected).ToJson()), (row, DoubledDatabase.Rendered(find.Filter).ToJson()));
    }

    [Theory]
    [InlineData("tryCount")]
    [InlineData("claimCount")]
    public async Task QueryAsync_DocumentWithNoCount_GivesSerializationFailed_D602(string count)
    {
        // Arrange
        var store = Store();
        await store.For(_t1).AddAsync([TestMessages.AnOutgoingMessage(tenant: _t1.Tenant)], Ct);
        var document = Assert.Single(Assert.Single(_database.InsertsOf(_outbox)));
        document["delivery"].AsBsonDocument.Remove(count); // a required count is missing
        _database.Finds(_outbox, document);

        // Act
        var page = await store.For(_t1).QueryAsync(new OutboxQuery(), Ct);

        // Assert
        Assert.Equal((count, (FailureType?)FailureTypes.SerializationFailed), (count, page.Failure?.Type));
    }

    [Fact]
    public async Task AddAsync_EmptyBatch_ReturnsNoErrorAndInsertsNothing()
    {
        // Act
        var error = await Store().For(_t1).AddAsync([], Ct);

        // Assert
        Assert.Null(error);
        Assert.Empty(_database.InsertsOf(_outbox));
    }

    [Fact]
    public async Task AddAsync_BatchWithAMessageOfAnotherTenant_ReturnsValidationFailedAndInsertsNothing()
    {
        // Arrange
        OutgoingMessage[] batch = [TestMessages.AnOutgoingMessage(tenant: _t1.Tenant), TestMessages.AnOutgoingMessage(tenant: new TenantId("t2"))];

        // Act
        var error = await Store().For(_t1).AddAsync(batch, Ct);

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, error?.Type);
        Assert.Empty(_database.InsertsOf(_outbox));
    }

    [Fact]
    public async Task AddAsync_BatchOfTwoMessages_InsertsBothDocumentsInOneCallWithNoTries()
    {
        // Arrange
        OutgoingMessage[] batch = [TestMessages.AnOutgoingMessage(tenant: _t1.Tenant), TestMessages.AnOutgoingMessage(tenant: _t1.Tenant)];

        // Act
        await Store().For(_t1).AddAsync(batch, Ct);

        // Assert
        var inserted = Assert.Single(_database.InsertsOf(_outbox));
        Assert.Equal(
            [(batch[0].Delivery.Id.ToString("D"), new BsonArray()), (batch[1].Delivery.Id.ToString("D"), new BsonArray())],
            inserted.Select(static document => (document["delivery"]["id"].AsString, document["tries"].AsBsonArray)));
    }

    [Fact]
    public async Task CountAsync_GroupOfAChannel_GivesTheCountWithTheChannel()
    {
        // Arrange
        _database.Aggregates(
            _outbox,
            BsonDocument.Parse("{ _id: { type: 'TestEvent', channel: 'Email', status: 'Failed', test: false }, count: 3, oldest: null }"));

        // Act
        var counts = await Store().For(_t1).CountAsync(new TrafficQuery(), Ct);

        // Assert
        Assert.Equal(
            [new MessageCount
            {
                Type = new MessageType("TestEvent"),
                Channel = _email,
                Status = DeliveryStatus.Failed,
                Test = false,
                Count = 3,
                OldestDueAtUtc = null,
            }],
            counts.Value);
    }

    [Fact]
    public async Task SetChannelDownAsync_ChannelWithNoState_InsertsTheDownDocumentWithEachField()
    {
        // Arrange
        var down = new ChannelDown
        {
            Channel = _email,
            Reason = ChannelDownReason.Errors,
            SinceUtc = _from,
            NextCheckAtUtc = _to,
            ErrorCode = 503,
            ErrorName = "Unavailable",
            Note = "note",
        };

        // Act
        await Store().SetChannelDownAsync(down, Ct);

        // Assert
        Assert.Equal(BsonDocument.Parse(_downDocument).ToJson(), WithNoId(Assert.Single(StateInserts())).ToJson());
    }

    [Fact]
    public async Task SetChannelUpAsync_DownChannel_InsertsTheUpDocumentWithThePreviousKindAndDuration()
    {
        // Arrange
        _database.Finds(_states, BsonDocument.Parse(_downDocument));

        // Act
        await Store().SetChannelUpAsync(_email, reason: null, _to, Ct);

        // Assert
        Assert.Equal(BsonDocument.Parse(_upDocument).ToJson(), WithNoId(Assert.Single(StateInserts())).ToJson());
    }

    [Fact]
    public async Task GetChannelStatesAsync_UpDocument_GivesTheUpStateWithThePreviousKindAndDuration()
    {
        // Arrange
        _database.Finds(_states, BsonDocument.Parse(_upDocument));

        // Act
        var states = await Store().GetChannelStatesAsync(_from, Ct);

        // Assert
        Assert.Equal(
            [new ChannelState
            {
                Channel = _email,
                Version = 2,
                Kind = ChannelStateKind.Up,
                SinceUtc = _to,
                PreviousKind = ChannelStateKind.Down,
                PreviousDuration = TimeSpan.FromDays(1),
                Reason = null,
                NextCheckAtUtc = null,
                ErrorCode = null,
                ErrorName = null,
                Note = null,
            }],
            states.Value);
    }

    [Fact]
    public async Task GetDownChannelsAsync_DownDocument_GivesTheDownChannelWithEachField()
    {
        // Arrange
        _database.Aggregates(_states, BsonDocument.Parse(_downDocument));

        // Act
        var downs = await Store().GetDownChannelsAsync(Ct);

        // Assert
        Assert.Equal(
            [new ChannelDown
            {
                Channel = _email,
                Reason = ChannelDownReason.Errors,
                SinceUtc = _from,
                NextCheckAtUtc = _to,
                ErrorCode = 503,
                ErrorName = "Unavailable",
                Note = "note",
            }],
            downs.Value);
    }

    [Fact]
    public async Task QueryAsync_FirstCall_CreatesTheFinishIndexOfTheStatusTheFinishTimeAndTheId_D520()
    {
        // Act
        await Store().For(_t1).QueryAsync(new OutboxQuery(), Ct);

        // Assert
        var finished = Assert.Single(IndexesCreated(), static index => index.Options.Name == "IX_MsgHatchOutbox_Finished");
        Assert.Equal(
            new BsonDocument { { "delivery.status", 1 }, { "delivery.finishedAtUtc.t", 1 }, { "_id", 1 } },
            ((BsonDocumentIndexKeysDefinition<BsonDocument>)finished.Keys).Document);
    }

    [Theory]
    [MemberData(nameof(RecordedFinishTimeRows))]
    public async Task RecordTryAsync_TryOfTheRow_WritesTheFinishTimeOfTheStatusAfterTheTry_D520(
        string row, PublishOutcome outcome, DateTime? nextTryAtUtc, string status, BsonValue expected)
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage(tenant: _t1.Tenant);
        var publishTry = new PublishTry
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = 1,
            StartedAtUtc = _from,
            FinishedAtUtc = _finishedAtUtc,
            Outcome = outcome,
            ProviderMessageId = null,
            ErrorCode = null,
            ErrorName = null,
            ErrorMessage = null,
        };

        // Act
        await Store().RecordTryAsync(message, publishTry, nextTryAtUtc, Ct);

        // Assert
        var set = DoubledDatabase.Rendered((UpdateDefinition<BsonDocument>)Assert.Single(_database.CallsOf(_outbox, nameof(IMongoCollection<>.UpdateOneAsync)))[1]!)["$set"];
        Assert.Equal((row, status, expected), (row, set["delivery.status"].AsString, set["delivery.finishedAtUtc"]));
    }

    [Fact]
    public async Task CancelAsync_PendingMessage_WritesTheTimeOfTheCancelAsTheFinishTime_D520()
    {
        // Act
        await Store().For(_t1).CancelAsync([Guid.NewGuid()], _finishedAtUtc, Ct);

        // Assert
        var update = Assert.Single(_database.CallsOf(_outbox, nameof(IMongoCollection<>.UpdateManyAsync)));
        Assert.Equal(
            new BsonDocument("$literal", _finishedAtDocument),
            DoubledDatabase.SetStageOf((UpdateDefinition<BsonDocument>)update[1]!)["delivery.finishedAtUtc"]);
    }

    [Fact]
    public void Constructor_EachCollection_ReadsThePrimaryAndWritesWithTheMajorityAndTheWriteTimeout_F1()
    {
        // Act
        _ = Store();

        // Assert
        Assert.Equal(
            [
                (_outbox, ReadPreference.Primary, DoubledDatabase.MajorityWithTheWriteTimeout),
                (_states, ReadPreference.Primary, DoubledDatabase.MajorityWithTheWriteTimeout),
            ],
            _database.CollectionsGot());
    }

    [Theory]
    [MemberData(nameof(DoubledDatabase.WriteTimeoutRangeRows), MemberType = typeof(DoubledDatabase))]
    public void Constructor_WriteTimeout_IsRefusedOutsideTheRangeOf1SecondTo10Minutes_D536(string row, TimeSpan writeTimeout, bool isRefused)
    {
        // Act
        var exception = Record.Exception(() => new MongoDbOutboxStore(_database.Database, writeTimeout, new MsgHatchJson(TestContentTypes.ARegistry())));

        // Assert
        Assert.Equal((row, isRefused), (row, exception is ArgumentOutOfRangeException { ParamName: "writeTimeout" }));
    }

    [Fact]
    public async Task RecordTryAsync_WriteConcernErrorOfTheUpdate_GivesUnavailableWithTheCodeOfTheError_D536()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage(tenant: _t1.Tenant);
        var publishTry = new PublishTry
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = 1,
            StartedAtUtc = _from,
            FinishedAtUtc = _finishedAtUtc,
            Outcome = PublishOutcome.Succeeded,
            ProviderMessageId = null,
            ErrorCode = null,
            ErrorName = null,
            ErrorMessage = null,
        };
        _database.Collection(_outbox)
            .UpdateOneAsync(Arg.Any<FilterDefinition<BsonDocument>>(), Arg.Any<UpdateDefinition<BsonDocument>>(), Arg.Any<UpdateOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<UpdateResult>(DoubledDatabase.WriteConcernException(64)));

        // Act
        var error = await Store().RecordTryAsync(message, publishTry, nextTryAtUtc: null, Ct);

        // Assert
        Assert.Equal(((FailureType?)FailureTypes.Unavailable, "MongoWriteConcernException (64)"), (error?.Type, error?.Message));
    }

    [Fact]
    public async Task ClaimDueAsync_WriteConcernErrorOfTheClaim_ReleasesTheDocumentsOfTheChannelAndGivesUnavailable_D537()
    {
        // Arrange
        _database.Collection(_outbox)
            .FindOneAndUpdateAsync(
                Arg.Any<FilterDefinition<BsonDocument>>(), Arg.Any<UpdateDefinition<BsonDocument>>(),
                Arg.Any<FindOneAndUpdateOptions<BsonDocument, BsonDocument>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<BsonDocument>(DoubledDatabase.WriteConcernException()));
        var expectedFilter = BsonDocument.Parse(
            "{ channel: 'Email', 'delivery.status': 'Pending', 'delivery.nextTryAtUtc.t': NumberLong('640290528600000000'), "
            + "'delivery.leaseUntilUtc.t': NumberLong('640290528600000000'), _id: { $nin: [] } }");
        var expectedUpdate = BsonDocument.Parse(
            "{ $set: { 'delivery.nextTryAtUtc': { d: ISODate('2030-01-01T00:00:00Z'), t: NumberLong('640290528000000000') }, 'delivery.leaseUntilUtc': null }, "
            + "$inc: { 'delivery.claimCount': -1 } }");

        // Act
        var result = await Store().ClaimDueAsync(_email, maxCount: 2, _from, TimeSpan.FromMinutes(1), Ct);

        // Assert
        var release = Assert.Single(_database.CallsOf(_outbox, nameof(IMongoCollection<>.UpdateManyAsync)));
        Assert.Equal(
            ((FailureType?)FailureTypes.Unavailable, expectedFilter.ToJson(), expectedUpdate.ToJson()),
            (result.Failure?.Type, DoubledDatabase.Rendered((FilterDefinition<BsonDocument>)release[0]!).ToJson(), DoubledDatabase.Rendered((UpdateDefinition<BsonDocument>)release[1]!).ToJson()));
    }

    [Fact]
    public async Task ClaimDueAsync_ClaimOfADocument_ReadsNoTriesOfTheDocument_F11()
    {
        // Act
        await Store().ClaimDueAsync(_email, maxCount: 1, _from, TimeSpan.FromMinutes(1), Ct);

        // Assert
        var claim = Assert.Single(_database.CallsOf(_outbox, nameof(IMongoCollection<>.FindOneAndUpdateAsync)));
        Assert.Equal(new BsonDocument("tries", 0), DoubledDatabase.Rendered(((FindOneAndUpdateOptions<BsonDocument>)claim[2]!).Projection));
    }

    [Fact]
    public async Task QueryAsync_FirstCall_CreatesTheIndexesOfTheOutboxWithNoIndexOnTheFlags_D375()
    {
        // Act
        await Store().For(_t1).QueryAsync(new OutboxQuery(), Ct);

        // Assert
        Assert.Equal(
            ["UX_MsgHatchOutbox_Id", "IX_MsgHatchOutbox_Due", "IX_MsgHatchOutbox_Created", "IX_MsgHatchOutbox_Target", "IX_MsgHatchOutbox_Source",
                "IX_MsgHatchOutbox_Finished"],
            IndexesCreated().Select(static index => index.Options.Name));
    }

    private MongoDbOutboxStore Store() => new(_database.Database, DoubledDatabase.WriteTimeout, new MsgHatchJson(TestContentTypes.ARegistry()));

    private IEnumerable<CreateIndexModel<BsonDocument>> IndexesCreated() =>
        _database.Collection(_outbox).Indexes.ReceivedCalls()
            .Where(static call => call.GetMethodInfo().Name == nameof(IMongoIndexManager<>.CreateManyAsync))
            .SelectMany(static call => (IEnumerable<CreateIndexModel<BsonDocument>>)call.GetArguments()[0]!);

    private IReadOnlyList<BsonDocument> StateInserts() =>
        [.. _database.CallsOf(_states, "InsertOneAsync").Select(static arguments => (BsonDocument)arguments[0]!)];

    private static BsonDocument WithNoId(BsonDocument document) => new(document.Where(static element => element.Name != "_id"));
}
