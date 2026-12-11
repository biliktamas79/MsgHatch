using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Data.MongoDb.Tests.Integration.TestTypes;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;

namespace MsgHatch.Data.MongoDb.Tests.Integration;

public sealed class MongoDbOutboxStoreIntegTests(MongoDbFixture server)
    : OutboxStoreTestsBase<MongoDbOutboxStore>(
        StoreRoles.OfOutbox(new MongoDbOutboxStore(server.Database("outbox").Database, TestDatabase.WriteTimeout, new MsgHatchJson(TestContentTypes.ARegistry()))),
        static (store, key) => store.For(key),
        _ => new MongoDbOutboxStoreTestData(server.Database("outbox")))
{
    private TestDatabase Database => server.Database("outbox");

    private BsonDocument StartTime => TimeOf(Now);

    [Fact]
    public async Task AddAsync_MessageWithNoTenantAndATrace_WritesTheEnumValuesAsTextTheFlagsAsAnInt64ANullTenantTheTraceAndNoTries_D375()
    {
        // Arrange
        var trace = new TestTrace("reason");
        var message = AMessage(TenantKey.None) with { Trace = trace };

        // Act
        await TenantStore(TenantKey.None).AddAsync([message], Ct);

        // Assert
        var document = Assert.Single(await DocumentsAsync());
        Assert.Equal(
            [BsonNull.Value, "Pending", StartTime, StartTime, BsonNull.Value, "User", 0L,
                new BsonDocument { { "$type", "Trace:Test@1" }, { "reason", trace.Reason } }, new BsonArray()],
            [document["tenant"], document["delivery"]["status"], document["delivery"]["createdAtUtc"], document["delivery"]["nextTryAtUtc"],
                document["delivery"]["leaseUntilUtc"], document["target"]["kind"], document["flags"], document["trace"], document["tries"]]);
    }

    [Fact]
    public async Task GetAsync_MessageWithATrace_GivesTheTraceBack()
    {
        // Arrange
        var trace = new TestTrace("reason");
        var message = AMessage(T1) with { Trace = trace };
        await TenantStore(T1).AddAsync([message], Ct);

        // Act
        var history = await TenantStore(T1).GetAsync(message.Delivery.Id, Ct);

        // Assert
        Assert.Equal(trace, history.Value!.Message.Trace);
    }

    [Fact]
    public async Task AddAsync_BatchOfThreeMessages_GivesTheDocumentsObjectIdsInTheOrderOfTheBatch()
    {
        // Arrange
        OutgoingMessage[] batch = [AMessage(T1), AMessage(T1), AMessage(T1)];

        // Act
        await TenantStore(T1).AddAsync(batch, Ct);

        // Assert
        Assert.Equal(
            batch.Select(static message => message.Delivery.Id.ToString("D")),
            (await DocumentsAsync()).Select(static document => document["delivery"]["id"].AsString));
    }

    [Fact]
    public async Task AddAsync_BatchWithAStoredIdFirst_StoresTheNewMessagesAfterIt()
    {
        // Arrange
        var stored = await AddAsync(AMessage(T1));
        OutgoingMessage[] batch = [stored, AMessage(T1), AMessage(T1)];

        // Act
        var error = await TenantStore(T1).AddAsync(batch, Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal(
            batch.Select(static message => message.Delivery.Id.ToString("D")),
            (await DocumentsAsync()).Select(static document => document["delivery"]["id"].AsString));
    }

    [Fact]
    public async Task AddAsync_MessageOfAnUnregisteredType_ReturnsSerializationFailedAndAddsNothingOfTheBatch()
    {
        // Arrange
        OutgoingMessage[] batch = [AMessage(T1), AMessage(T1) with { ContentType = "Test:Unknown" }];

        // Act
        var error = await TenantStore(T1).AddAsync(batch, Ct);

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, error?.Type);
        Assert.Empty(await TestData.GetStoredAsync(Ct));
    }

    [Fact]
    public async Task SetChannelDownAsync_ReasonErrors_WritesTheStateDocumentWithTheEnumValuesAndTheTimes()
    {
        // Arrange
        const int errorCode = 503;
        const string errorName = "Unavailable";
        var down = new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Errors,
            SinceUtc = Now,
            NextCheckAtUtc = Now,
            ErrorCode = errorCode,
            ErrorName = errorName,
            Note = null,
        };

        // Act
        await Store.SetChannelDownAsync(down, Ct);

        // Assert
        var document = Assert.Single(await Database.DocumentsAsync(MongoDbOutboxStore.ChannelStateCollectionName, Ct));
        Assert.Equal(Now, document["_id"].AsObjectId.CreationTime);
        document.Remove("_id");
        Assert.Equal(
            new BsonDocument
            {
                { "channel", TestChannel.Id.Name }, { "version", 1 }, { "kind", "Down" }, { "sinceUtc", StartTime }, { "previousKind", BsonNull.Value },
                { "previousDurationMs", BsonNull.Value },
                { "reason", "Errors" }, { "nextCheckAtUtc", StartTime }, { "errorCode", errorCode }, { "errorName", errorName }, { "note", BsonNull.Value },
            },
            document);
    }

    [Fact]
    public async Task SetChannelUpAsync_DownChannel_WritesTheDurationOfTheDownStateAsWholeMilliseconds()
    {
        // Arrange
        await Store.SetChannelDownAsync(new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Errors,
            SinceUtc = Now,
            NextCheckAtUtc = Now,
            ErrorCode = 503,
            ErrorName = "Unavailable",
            Note = null,
        }, Ct);

        // Act
        await Store.SetChannelUpAsync(TestChannel.Id, reason: null, Now.AddMinutes(90), Ct);

        // Assert
        var up = (await Database.DocumentsAsync(MongoDbOutboxStore.ChannelStateCollectionName, Ct)).Single(static document => document["version"] == 2);
        Assert.Equal(
            (new BsonString("Up"), new BsonString("Down"), new BsonInt64(5_400_000), BsonNull.Value),
            (up["kind"], up["previousKind"], up["previousDurationMs"], up["reason"]));
    }

    [Fact]
    public async Task SetChannelDownAsync_VersionThatIsStored_KeepsTheStoredDocumentAndAddsTheNextVersion()
    {
        // Arrange
        await Store.SetChannelDownAsync(new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Operator,
            SinceUtc = Now,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = "first",
        }, Ct);
        await Store.SetChannelUpAsync(TestChannel.Id, reason: null, Now, Ct);
        var second = new MongoDbOutboxStore(Database.Database, TestDatabase.WriteTimeout, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var added = await second.SetChannelDownAsync(new ChannelDown
        {
            Channel = TestChannel.Id,
            Reason = ChannelDownReason.Operator,
            SinceUtc = Now,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = "second",
        }, Ct);

        // Assert
        Assert.Equal(
            (true, "first,,second"),
            (added.Value, string.Join(',', (await Store.GetChannelStatesAsync(DateTime.MinValue, Ct)).Value.OrderBy(static row => row.Version).Select(static row => row.Note))));
    }

    [Fact]
    public async Task ClaimDueAsync_SecondStoreOnTheSameDatabase_ClaimsTheMessageOfTheFirstStore()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var second = new MongoDbOutboxStore(Database.Database, TestDatabase.WriteTimeout, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var result = await second.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
    }

    [Fact]
    public async Task RecordTryAsync_TryNumberThatIsAlreadyRecorded_ChangesNothingAndKeepsOneTry()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var publishTry = ATransientErrorTry(message);
        await Store.RecordTryAsync(message, publishTry, Now.AddMinutes(1), Ct);
        var document = Assert.Single(await DocumentsAsync());

        // Act
        var error = await Store.RecordTryAsync(message, publishTry, Now.AddMinutes(1), Ct);

        // Assert
        Assert.Null(error);
        Assert.Equal((document, 1), (Assert.Single(await DocumentsAsync()), document["tries"].AsBsonArray.Count));
    }

    [Fact]
    public async Task RecordTryAsync_FirstTry_WritesTheTryWithEachTimeAsADateAndTicks()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        var publishTry = ATransientErrorTry(message);

        // Act
        await Store.RecordTryAsync(message, publishTry, Now.AddMinutes(1), Ct);

        // Assert
        Assert.Equal(
            new BsonDocument
            {
                { "tryNumber", publishTry.TryNumber }, { "startedAtUtc", TimeOf(publishTry.StartedAtUtc) }, { "finishedAtUtc", TimeOf(publishTry.FinishedAtUtc) },
                { "outcome", "TransientError" }, { "providerMessageId", BsonNull.Value }, { "providerResponse", BsonNull.Value },
                { "errorCode", publishTry.ErrorCode }, { "errorName", publishTry.ErrorName },
                { "errorMessage", BsonNull.Value },
            },
            Assert.Single(Assert.Single(await DocumentsAsync())["tries"].AsBsonArray));
    }

    [Fact]
    public async Task ClaimDueAsync_ClaimOfMaxCountDocuments_GivesNowAsTheNextDueTimeBecauseMoreDocumentsCanBeDue()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await AddAsync(AMessage(T1, nextTryAtUtc: Now.AddSeconds(5)));

        // Act
        var result = await ClaimAsync(maxCount: 1);

        // Assert
        Assert.Equal((1, (DateTime?)Now), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
    }

    [Fact]
    public async Task ClaimDueAsync_TwentyMessagesWithTheSameDueTime_ClaimsThemInTheOrderOfTheirAdd()
    {
        // Arrange
        OutgoingMessage[] messages = [.. Enumerable.Range(0, 20).Select(_ => AMessage(T1))];
        await TenantStore(T1).AddAsync(messages, Ct);

        // Act
        var result = await ClaimAsync(maxCount: 20);

        // Assert
        Assert.Equal(messages.Select(static m => m.Delivery.Id), result.Value.Messages.Select(static m => m.Delivery.Id));
    }

    [Fact]
    public async Task ClaimDueAsync_SameDueTimeAndALaterCreationTimeOfTheFirstAdd_ClaimsInTheOrderOfTheObjectIdsOfTheCreationTimes()
    {
        // Arrange
        var addedFirst = AMessage(T1);
        addedFirst = addedFirst with { Delivery = addedFirst.Delivery with { CreatedAtUtc = Now.AddSeconds(1) } };
        var addedSecond = AMessage(T1);
        await TenantStore(T1).AddAsync([addedFirst], Ct);
        await TenantStore(T1).AddAsync([addedSecond], Ct);

        // Act
        var result = await ClaimAsync(maxCount: 2);

        // Assert
        Assert.Equal([addedSecond.Delivery.Id, addedFirst.Delivery.Id], result.Value.Messages.Select(static m => m.Delivery.Id));
    }

    [Fact]
    public async Task ClaimDueAsync_DocumentWithAnEnvelopeThatIsNotAnObject_FailsTheDocumentAndClaimsTheOtherMessage()
    {
        // Arrange
        var unreadable = await AddAsync(AMessage(T1));
        var message = await AddAsync(AMessage(T1));
        await ChangeAsync(unreadable, new BsonDocument("$set", new BsonDocument("envelope", "{ not json")));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(message.Delivery.Id, Assert.Single(result.Value.Messages).Delivery.Id);
        var delivery = (await DocumentsAsync())[0]["delivery"];
        Assert.Equal(["Failed", "SerializationFailed", BsonNull.Value], [delivery["status"], delivery["lastError"].AsString.Split(':')[0], delivery["leaseUntilUtc"]]);
    }

    [Fact]
    public async Task ClaimDueAsync_DocumentWithANewerVersionThanTheCode_StaysPendingWithItsLeaseEndAsTheNextDueTime()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        await ChangeAsync(message, new BsonDocument("$set", new BsonDocument("contentVersion", 2)));

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal((0, (DateTime?)Now.AddSeconds(30)), (result.Value.Messages.Count, result.Value.NextDueAtUtc));
        var delivery = Assert.Single(await DocumentsAsync())["delivery"];
        Assert.Equal(["Pending", Now.AddSeconds(30).Ticks], [delivery["status"], delivery["nextTryAtUtc"]["t"]]);
    }

    [Fact]
    public async Task ClaimDueAsync_DownDocumentWithAnUnknownReason_ReturnsSerializationFailed()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await Store.SetChannelDownAsync(
            new ChannelDown
            {
                Channel = TestChannel.Id,
                Reason = ChannelDownReason.Operator,
                SinceUtc = Now,
                NextCheckAtUtc = null,
                ErrorCode = null,
                ErrorName = null,
                Note = "maintenance",
            }, Ct);
        await Database.Collection(MongoDbOutboxStore.ChannelStateCollectionName).UpdateOneAsync(
            FilterDefinition<BsonDocument>.Empty, new BsonDocument("$set", new BsonDocument("reason", "Unknown")), cancellationToken: Ct);

        // Act
        var result = await ClaimAsync();

        // Assert
        Assert.Equal(FailureTypes.SerializationFailed, result.Failure?.Type);
    }

    [Fact]
    public async Task ClaimDueAsync_ServerThatCannotBeReached_ReturnsUnavailable()
    {
        // Arrange
        var store = new MongoDbOutboxStore(UnreachableServer.Database, TestDatabase.WriteTimeout, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var result = await store.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, result.Failure?.Type);
    }

    [Fact]
    public async Task QueryAsync_ClaimedMessage_GivesEachTimeWithTheKindUtc()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await ClaimAsync();

        // Act
        var page = await TenantStore(T1).QueryAsync(new OutboxQuery {  }, Ct);

        // Assert
        var delivery = Assert.Single(page.Value.Items).Delivery;
        Assert.Equal([DateTimeKind.Utc, DateTimeKind.Utc, DateTimeKind.Utc], [delivery.CreatedAtUtc.Kind, delivery.NextTryAtUtc.Kind, delivery.LeaseUntilUtc!.Value.Kind]);
    }

    [Fact]
    public async Task ClaimDueAsync_FirstClaim_CreatesThePartialClaimIndexWithTheIdAsItsLastKey()
    {
        // Act
        await ClaimAsync();

        // Assert
        var indexes = await (await Database.Collection(MongoDbOutboxStore.CollectionName).Indexes.ListAsync(Ct)).ToListAsync(Ct);
        var due = Assert.Single(indexes, static index => index["name"] == "IX_MsgHatchOutbox_Due");
        Assert.Equal(
            (new BsonDocument { { "channel", 1 }, { "delivery.nextTryAtUtc.t", 1 }, { "_id", 1 } }, new BsonDocument("delivery.status", "Pending")),
            (due["key"].AsBsonDocument, due["partialFilterExpression"].AsBsonDocument));
    }

    [Fact]
    public async Task ClaimDueAsync_FirstClaim_CreatesTheFinishIndexOfTheStatusTheFinishTimeAndTheId_D520()
    {
        // Act
        await ClaimAsync();

        // Assert
        var indexes = await (await Database.Collection(MongoDbOutboxStore.CollectionName).Indexes.ListAsync(Ct)).ToListAsync(Ct);
        var finished = Assert.Single(indexes, static index => index["name"] == "IX_MsgHatchOutbox_Finished");
        Assert.Equal(
            new BsonDocument { { "delivery.status", 1 }, { "delivery.finishedAtUtc.t", 1 }, { "_id", 1 } }, finished["key"].AsBsonDocument);
    }

    private static BsonDocument TimeOf(DateTime time) => new() { { "d", new BsonDateTime(time) }, { "t", time.Ticks } };

    private PublishTry ATransientErrorTry(OutgoingMessage message) =>
        new()
        {
            OutgoingMessageId = message.Delivery.Id,
            TryNumber = 1,
            StartedAtUtc = Now,
            FinishedAtUtc = Now.AddSeconds(1),
            Outcome = PublishOutcome.TransientError,
            ProviderMessageId = null,
            ErrorCode = 429,
            ErrorName = "RateLimited",
            ErrorMessage = null,
        };

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task QueryAsync_LimitBelowOne_GivesValidationFailed_D385(int limit)
    {
        // Arrange
        await AddAsync(AMessage(T1));
        var query = new OutboxQuery { Limit = limit }; // F-6: MongoDB reads each document for the limit 0

        // Act
        var page = await TenantStore(T1).QueryAsync(query, Ct);

        // Assert
        Assert.Equal(FailureTypes.ValidationFailed, page.Failure?.Type);
    }

    private Task<List<BsonDocument>> DocumentsAsync() => Database.DocumentsAsync(MongoDbOutboxStore.CollectionName, Ct);

    private Task ChangeAsync(OutgoingMessage message, BsonDocument update) =>
        Database.ChangeAsync(MongoDbOutboxStore.CollectionName, message.Delivery.Id, update, Ct);

    [Fact]
    public async Task ClaimDueAsync_NewStoreInstanceOnTheSameStorage_GivesTheClaimCount2()
    {
        // Arrange
        await AddAsync(AMessage(T1));
        await ClaimAsync(); // the first instance claims, and ends with no record and no release, as a process that stops
        Time.Advance(TimeSpan.FromSeconds(31));
        var second = new MongoDbOutboxStore(Database.Database, TestDatabase.WriteTimeout, new MsgHatchJson(TestContentTypes.ARegistry()));

        // Act
        var claimed = await second.ClaimDueAsync(TestChannel.Id, 10, Now, TimeSpan.FromSeconds(30), Ct);

        // Assert
        var delivery = Assert.Single(claimed.Value.Messages).Delivery;
        Assert.Equal((2, 0), (delivery.ClaimCount, delivery.TryCount));
    }

    [Fact]
    public async Task ClaimDueAsync_DocumentOfAnEarlierVersionWithNoClaimCount_GivesTheClaimCount1()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        await ChangeAsync(message, new BsonDocument("$unset", new BsonDocument("delivery.claimCount", string.Empty)));
        var fieldsBefore = Assert.Single(await DocumentsAsync())["delivery"].AsBsonDocument.Names.Contains("claimCount");

        // Act
        var claimed = Assert.Single((await ClaimAsync()).Value.Messages);

        // Assert
        var stored = Assert.Single(await DocumentsAsync())["delivery"]["claimCount"];
        Assert.Equal((false, 1, (BsonValue)new BsonInt32(1)), (fieldsBefore, claimed.Delivery.ClaimCount, stored));
    }

    [Fact]
    public async Task QueryAsync_DocumentOfAnEarlierVersionWithNoClaimCount_GivesTheClaimCount0()
    {
        // Arrange
        var message = await AddAsync(AMessage(T1));
        await ChangeAsync(message, new BsonDocument("$unset", new BsonDocument("delivery.claimCount", string.Empty)));

        // Act
        var page = await TenantStore(T1).QueryAsync(new OutboxQuery {  }, Ct);

        // Assert
        var delivery = Assert.Single(page.Value.Items).Delivery;
        Assert.Equal((message.Delivery.Id, 0), (delivery.Id, delivery.ClaimCount));
    }

    [Fact]
    public async Task PurgeAsync_1000FinishedDocuments_ReadsThroughTheIndexOfTheFinishTime()
    {
        // Arrange
        using var plan = new PurgePlan(server.ConnectionString, Database.Database.DatabaseNamespace.DatabaseName);
        await TenantStore(T1).AddAsync(FinishedMessages(1000), Ct);
        await new MongoDbOutboxStore(plan.Database, TestDatabase.WriteTimeout, new MsgHatchJson(TestContentTypes.ARegistry())).PurgeAsync(Now.AddMinutes(-500), maxCount: 100, Ct);

        // Act
        var stages = await plan.StagesOfTheFindAsync(Ct);

        // Assert
        Assert.Equal(
            (false, false, "IX_MsgHatchOutbox_Finished"),
            (stages.Any(static stage => stage.Stage == "COLLSCAN"), stages.Any(static stage => stage.Stage == "SORT"),
                string.Join(',', stages.Where(static stage => stage.Stage == "IXSCAN").Select(static stage => stage.IndexName).Distinct())));
    }

    /// <summary>Finished messages of the 3 final statuses, one each minute before now.</summary>
    private OutgoingMessage<TestEnvelope>[] FinishedMessages(int count)
    {
        DeliveryStatus[] statuses = [DeliveryStatus.Done, DeliveryStatus.Failed, DeliveryStatus.Cancelled];
        return [.. Enumerable.Range(1, count).Select(minutes => Finished(AMessage(T1), statuses[minutes % 3], Now.AddMinutes(-minutes)))];
    }
}
