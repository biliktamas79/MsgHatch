using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Data.MongoDb.Tests.Unit;

/// <summary>
/// The claim of due documents (D103, D121, D144): a document that the code cannot read stays out of the result, a permanent
/// error fails it, and a transient error keeps it leased (section 4.13). The next due time comes from the store only when
/// the claim got fewer documents than its maximum.
/// </summary>
public sealed partial class MongoDbInboxStoreUnitTests
{
    private static readonly TimeSpan _lease = TimeSpan.FromMinutes(1);

    /// <summary>The update of the release: due at the time of the claim, no lease, and the count of the claim taken back.</summary>
    private static readonly string _giveBackUpdate = BsonDocument.Parse(
        "{ $set: { 'delivery.nextTryAtUtc': { d: ISODate('2030-01-01T00:00:00Z'), t: NumberLong('640290528000000000') }, 'delivery.leaseUntilUtc': null }, "
        + "$inc: { 'delivery.claimCount': -1 } }").ToJson();

    [Fact]
    public async Task ClaimDueAsync_DocumentWithAnEventThatIsNoObject_FailsTheDocumentAndClaimsTheNextOne()
    {
        // Arrange
        var store = Store();
        var (unreadable, readable) = (await StoredDocumentAsync(store), await StoredDocumentAsync(store));
        unreadable["event"] = "text"; // not an object
        ClaimGives(unreadable, readable);

        // Act
        var result = await store.ClaimDueAsync(maxCount: 2, TestMessages.CreatedAtUtc, _lease, Ct);

        // Assert
        Assert.Equal([readable["delivery"]["id"].AsString], result.Value.Messages.Select(static message => message.Delivery.Id.ToString("D")));
        var update = Assert.Single(_database.CallsOf(_inbox, nameof(IMongoCollection<>.UpdateOneAsync)));
        Assert.Equal(
            (new BsonDocument("_id", unreadable["_id"]).ToJson(), new BsonDocument("$literal", "Failed").ToJson()),
            (DoubledDatabase.Rendered((FilterDefinition<BsonDocument>)update[0]!).ToJson(),
                DoubledDatabase.SetStageOf((UpdateDefinition<BsonDocument>)update[1]!)["delivery.status"].ToJson()));
    }

    [Fact]
    public async Task ClaimDueAsync_DocumentOfANewerVersionThanTheCode_KeepsTheDocumentLeasedAndClaimsTheNextOne()
    {
        // Arrange
        var store = Store();
        var (newer, readable) = (await StoredDocumentAsync(store), await StoredDocumentAsync(store));
        newer["contentVersion"] = 3; // newer than the registered version 2
        ClaimGives(newer, readable);

        // Act
        var result = await store.ClaimDueAsync(maxCount: 2, TestMessages.CreatedAtUtc, _lease, Ct);

        // Assert
        Assert.Equal([readable["delivery"]["id"].AsString], result.Value.Messages.Select(static message => message.Delivery.Id.ToString("D")));
        Assert.Empty(_database.CallsOf(_inbox, nameof(IMongoCollection<>.UpdateOneAsync)));
    }

    [Fact]
    public async Task ClaimDueAsync_ClaimOfTheMaxCount_GivesNowAsTheNextDueTime()
    {
        // Arrange
        var store = Store();
        ClaimGives(await StoredDocumentAsync(store));

        // Act
        var result = await store.ClaimDueAsync(maxCount: 1, TestMessages.CreatedAtUtc, _lease, Ct);

        // Assert
        Assert.Equal((1, (DateTime?)TestMessages.CreatedAtUtc), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
        Assert.Empty(_database.FindsOf(_inbox));
    }

    [Fact]
    public async Task ClaimDueAsync_ClaimOfFewerDocumentsThanTheMaxCount_GivesTheEarliestDueTimeOfThePendingDocuments()
    {
        // Arrange
        _database.Finds(_inbox, BsonDocument.Parse("{ delivery: { nextTryAtUtc: { d: ISODate('2030-01-02T00:00:00Z'), t: NumberLong('640291392000000000') } } }"));

        // Act
        var result = await Store().ClaimDueAsync(maxCount: 1, TestMessages.CreatedAtUtc, _lease, Ct);

        // Assert
        Assert.Equal((0, (DateTime?)_to), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
    }

    [Fact]
    public async Task ClaimDueAsync_NoPendingDocument_GivesNoNextDueTime()
    {
        // Act
        var result = await Store().ClaimDueAsync(maxCount: 1, TestMessages.CreatedAtUtc, _lease, Ct);

        // Assert
        Assert.Equal((0, (DateTime?)null), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
    }

    [Fact]
    public async Task ClaimDueAsync_WriteConcernErrorOfTheClaim_ReleasesTheDocumentsOfTheClaimAndGivesUnavailable_D537()
    {
        // Arrange
        var store = Store();
        ClaimGivesThenThrows(DoubledDatabase.WriteConcernException(), await StoredDocumentAsync(store));

        // Act
        var result = await store.ClaimDueAsync(maxCount: 2, TestMessages.CreatedAtUtc, _lease, Ct);

        // Assert
        var release = Assert.Single(_database.CallsOf(_inbox, nameof(IMongoCollection<>.UpdateManyAsync)));
        Assert.Equal(
            ((FailureType?)FailureTypes.Unavailable, GiveBackFilter(kept: []), _giveBackUpdate),
            (result.Failure?.Type, DoubledDatabase.Rendered((FilterDefinition<BsonDocument>)release[0]!).ToJson(), DoubledDatabase.Rendered((UpdateDefinition<BsonDocument>)release[1]!).ToJson()));
    }

    [Fact]
    public async Task ClaimDueAsync_ErrorOfTheNextDueRead_ReleasesTheDocumentsOfTheClaim_D537()
    {
        // Arrange
        var store = Store();
        ClaimGives(await StoredDocumentAsync(store));
        _database.Collection(_inbox)
            .FindAsync(Arg.Any<FilterDefinition<BsonDocument>>(), Arg.Any<FindOptions<BsonDocument, BsonDocument>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IAsyncCursor<BsonDocument>>(new MongoException("The server is not reachable.")));

        // Act
        var result = await store.ClaimDueAsync(maxCount: 2, TestMessages.CreatedAtUtc, _lease, Ct);

        // Assert
        Assert.Equal(((FailureType?)FailureTypes.Unavailable, 1), (result.Failure?.Type, _database.CallsOf(_inbox, nameof(IMongoCollection<>.UpdateManyAsync)).Count));
    }

    [Fact]
    public async Task ClaimDueAsync_WriteConcernErrorAfterADocumentOfANewerVersion_KeepsThatDocumentOutOfTheRelease_D537()
    {
        // Arrange
        var store = Store();
        var newer = await StoredDocumentAsync(store);
        newer["contentVersion"] = 3; // newer than the registered version 2
        ClaimGivesThenThrows(DoubledDatabase.WriteConcernException(), newer);

        // Act
        await store.ClaimDueAsync(maxCount: 2, TestMessages.CreatedAtUtc, _lease, Ct);

        // Assert
        var release = Assert.Single(_database.CallsOf(_inbox, nameof(IMongoCollection<>.UpdateManyAsync)));
        Assert.Equal(GiveBackFilter(kept: [newer["_id"]]), DoubledDatabase.Rendered((FilterDefinition<BsonDocument>)release[0]!).ToJson());
    }

    [Fact]
    public async Task ClaimDueAsync_WriteConcernErrorOfTheClaimAndOfTheRelease_GivesTheFirstError_D537()
    {
        // Arrange
        var store = Store();
        var first = DoubledDatabase.WriteConcernException(64);
        ClaimGivesThenThrows(first, await StoredDocumentAsync(store));
        _database.Collection(_inbox)
            .UpdateManyAsync(Arg.Any<FilterDefinition<BsonDocument>>(), Arg.Any<UpdateDefinition<BsonDocument>>(), Arg.Any<UpdateOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<UpdateResult>(DoubledDatabase.WriteConcernException(100)));

        // Act
        var result = await store.ClaimDueAsync(maxCount: 2, TestMessages.CreatedAtUtc, _lease, Ct);

        // Assert
        Assert.Same(first, result.Failure?.Exception);
    }

    [Fact]
    public async Task ClaimDueAsync_CancelDuringTheClaim_ReleasesNothingAndGivesOperationCancelled_D537()
    {
        // Arrange
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancel.CancelAsync();
        ClaimGivesThenThrows(new OperationCanceledException(cancel.Token));

        // Act
        var result = await Store().ClaimDueAsync(maxCount: 2, TestMessages.CreatedAtUtc, _lease, cancel.Token);

        // Assert
        Assert.Equal(((FailureType?)FailureTypes.OperationCancelled, 0), (result.Failure?.Type, _database.CallsOf(_inbox, nameof(IMongoCollection<>.UpdateManyAsync)).Count));
    }

    [Fact]
    public async Task ClaimDueAsync_ClaimThatEndsWithNoError_ReleasesNothing_D537()
    {
        // Arrange
        var store = Store();
        ClaimGives(await StoredDocumentAsync(store));

        // Act
        await store.ClaimDueAsync(maxCount: 1, TestMessages.CreatedAtUtc, _lease, Ct);

        // Assert
        Assert.Empty(_database.CallsOf(_inbox, nameof(IMongoCollection<>.UpdateManyAsync)));
    }

    /// <summary>
    /// The filter of the release of a claim at <see cref="TestMessages.CreatedAtUtc"/> with <see cref="_lease"/>: the pending
    /// documents whose due time and lease end are the lease end of the claim, but the kept documents. The lease end is
    /// 2030-01-01T00:01:00Z.
    /// </summary>
    private static string GiveBackFilter(BsonValue[] kept) =>
        new BsonDocument
        {
            { "delivery.status", "Pending" },
            { "delivery.nextTryAtUtc.t", 640290528600000000L },
            { "delivery.leaseUntilUtc.t", 640290528600000000L },
            { "_id", new BsonDocument("$nin", new BsonArray(kept)) },
        }.ToJson();

    /// <summary>Makes the claims of the store give the documents one by one, and then throw the exception.</summary>
    private void ClaimGivesThenThrows(Exception exception, params BsonDocument[] documents)
    {
        Task<BsonDocument>[] answers = [.. documents.Select(static document => Task.FromResult(document)), Task.FromException<BsonDocument>(exception)];
        _database.Collection(_inbox)
            .FindOneAndUpdateAsync(
                Arg.Any<FilterDefinition<BsonDocument>>(), Arg.Any<UpdateDefinition<BsonDocument>>(),
                Arg.Any<FindOneAndUpdateOptions<BsonDocument, BsonDocument>>(), Arg.Any<CancellationToken>())
            .Returns(answers[0], answers[1..]);
    }

    /// <summary>Adds a message through the store, and gives its inserted document.</summary>
    private async Task<BsonDocument> StoredDocumentAsync(MongoDbInboxStore store)
    {
        await store.For(_t1).AddAsync(AMessage(), Ct);
        return Assert.Single(_database.InsertsOf(_inbox)[^1]);
    }

    /// <summary>Makes the claims of the store give the documents one by one, and then no document.</summary>
    private void ClaimGives(params BsonDocument[] documents) =>
        _database.Collection(_inbox)
            .FindOneAndUpdateAsync(
                Arg.Any<FilterDefinition<BsonDocument>>(), Arg.Any<UpdateDefinition<BsonDocument>>(),
                Arg.Any<FindOneAndUpdateOptions<BsonDocument, BsonDocument>>(), Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult<BsonDocument>(documents[0]),
                [.. documents.Skip(1).Select(static document => Task.FromResult<BsonDocument>(document)), Task.FromResult<BsonDocument>(null!)]);
}
