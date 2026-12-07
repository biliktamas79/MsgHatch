using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;

namespace MsgHatch.Data.MongoDb.Tests.Unit;

/// <summary>
/// The finish time <c>delivery.finishedAtUtc</c> of the inbox (D507, D520): each write of a status writes it, the time of
/// a final status and null for the status <see cref="DeliveryStatus.Pending"/>, and the index of the purge reads it.
/// </summary>
public sealed partial class MongoDbInboxStoreUnitTests
{
    private const string _finishedAtUtc = "delivery.finishedAtUtc";

    private static readonly DateTime _triedAtUtc = new(2030, 1, 1, 0, 0, 5, DateTimeKind.Utc);

    public static TheoryData<string, DeliveryState, BsonValue> AddedFinishTimeRows => new()
    {
        { "pending with no try", Delivered(DeliveryStatus.Pending, lastTryAtUtc: null), BsonNull.Value },
        { "pending with a try", Delivered(DeliveryStatus.Pending, _triedAtUtc), BsonNull.Value },
        { "done with a try", Delivered(DeliveryStatus.Done, _triedAtUtc), TimeDocument(_triedAtUtc) },
        { "failed with a try", Delivered(DeliveryStatus.Failed, _triedAtUtc), TimeDocument(_triedAtUtc) },
        { "cancelled with no try", Delivered(DeliveryStatus.Cancelled, lastTryAtUtc: null), TimeDocument(TestMessages.CreatedAtUtc) },
    };

    [Theory]
    [MemberData(nameof(AddedFinishTimeRows))]
    public async Task AddAsync_DeliveryStateOfTheRow_WritesTheFinishTimeOfTheState_D520(string row, DeliveryState delivery, BsonValue expected)
    {
        // Arrange
        var message = TestMessages.AReceivedMessage(new TestEvent("text"), _t1.Tenant, delivery: delivery);

        // Act
        await Store().For(_t1).AddAsync(message, Ct);

        // Assert
        var document = Assert.Single(Assert.Single(_database.InsertsOf(_inbox)));
        Assert.Equal((row, expected), (row, document["delivery"]["finishedAtUtc"]));
    }

    [Fact]
    public async Task CompleteAsync_ClaimedMessage_WritesTheTryTimeAsTheFinishTime_D520()
    {
        // Act
        await Store().CompleteAsync(AMessage(), _triedAtUtc, Ct);

        // Assert
        Assert.Equal(TimeDocument(_triedAtUtc), SetOfTheUpdate()[_finishedAtUtc]);
    }

    [Fact]
    public async Task FailAsync_NoNextTry_WritesTheTryTimeAsTheFinishTime_D520()
    {
        // Act
        await Store().FailAsync(AMessage(), "Unavailable: The service is down.", _triedAtUtc, nextTryAtUtc: null, Ct);

        // Assert
        Assert.Equal(("Failed", TimeDocument(_triedAtUtc)), (SetOfTheUpdate()["delivery.status"].AsString, SetOfTheUpdate()[_finishedAtUtc]));
    }

    [Fact]
    public async Task FailAsync_NextTry_WritesNoFinishTime_D520()
    {
        // Act
        await Store().FailAsync(AMessage(), "Unavailable: The service is down.", _triedAtUtc, nextTryAtUtc: _triedAtUtc.AddMinutes(1), Ct);

        // Assert
        Assert.Equal(("Pending", (BsonValue)BsonNull.Value), (SetOfTheUpdate()["delivery.status"].AsString, SetOfTheUpdate()[_finishedAtUtc]));
    }

    [Fact]
    public async Task CancelAsync_PendingMessage_WritesTheLastTryOrElseTheCreationTimeAsTheFinishTime_D520()
    {
        // Act
        await Store().For(_t1).CancelAsync([Guid.NewGuid()], _triedAtUtc, Ct);

        // Assert
        var update = Assert.Single(_database.CallsOf(_inbox, nameof(IMongoCollection<>.UpdateManyAsync)));
        Assert.Equal(_lastTryOrCreationTime, DoubledDatabase.SetStageOf((UpdateDefinition<BsonDocument>)update[1]!)[_finishedAtUtc]);
    }

    [Fact]
    public async Task RetryAsync_FailedMessage_WritesNoFinishTime_D520()
    {
        // Act
        await Store().For(_t1).RetryAsync([Guid.NewGuid()], _triedAtUtc, addedTries: 1, Ct);

        // Assert
        var update = Assert.Single(_database.CallsOf(_inbox, nameof(IMongoCollection<>.UpdateManyAsync)));
        Assert.Equal(BsonNull.Value, DoubledDatabase.SetStageOf((UpdateDefinition<BsonDocument>)update[1]!)[_finishedAtUtc]);
    }

    [Fact]
    public async Task ClaimDueAsync_DocumentWithAPermanentError_WritesTheLastTryOrElseTheCreationTimeAsTheFinishTime_D520()
    {
        // Arrange
        var store = Store();
        var unreadable = await StoredDocumentAsync(store);
        unreadable["event"] = "text"; // not an object
        ClaimGives(unreadable);

        // Act
        await store.ClaimDueAsync(maxCount: 1, TestMessages.CreatedAtUtc, _lease, Ct);

        // Assert
        var update = Assert.Single(_database.CallsOf(_inbox, nameof(IMongoCollection<>.UpdateOneAsync)));
        Assert.Equal(_lastTryOrCreationTime, DoubledDatabase.SetStageOf((UpdateDefinition<BsonDocument>)update[1]!)[_finishedAtUtc]);
    }

    [Fact]
    public async Task ClaimDueAsync_FirstCall_CreatesTheFinishIndexOfTheStatusTheFinishTimeAndTheId_D520()
    {
        // Act
        await Store().ClaimDueAsync(1, TestMessages.CreatedAtUtc, TimeSpan.FromMinutes(1), Ct);

        // Assert
        var indexes = (IEnumerable<CreateIndexModel<BsonDocument>>)Assert.Single(IndexCreations())[0]!;
        var finished = Assert.Single(indexes, static index => index.Options.Name == "IX_MsgHatchInbox_Finished");
        Assert.Equal(
            new BsonDocument { { "delivery.status", 1 }, { "delivery.finishedAtUtc.t", 1 }, { "_id", 1 } },
            ((BsonDocumentIndexKeysDefinition<BsonDocument>)finished.Keys).Document);
    }

    private static readonly BsonDocument _lastTryOrCreationTime =
        BsonDocument.Parse("{ $ifNull: ['$delivery.lastTryAtUtc', '$delivery.createdAtUtc'] }");

    private static DeliveryState Delivered(DeliveryStatus status, DateTime? lastTryAtUtc) =>
        TestMessages.ADeliveryState() with { Status = status, LastTryAtUtc = lastTryAtUtc };

    private static BsonDocument TimeDocument(DateTime time) =>
        new() { { "d", new BsonDateTime(time) }, { "t", time.Ticks } };

    /// <summary>The fields of the <c>$set</c> of the one <c>updateOne</c> of the inbox.</summary>
    private BsonDocument SetOfTheUpdate() =>
        DoubledDatabase.Rendered((UpdateDefinition<BsonDocument>)Assert.Single(_database.CallsOf(_inbox, nameof(IMongoCollection<>.UpdateOneAsync)))[1]!)["$set"]
            .AsBsonDocument;
}
