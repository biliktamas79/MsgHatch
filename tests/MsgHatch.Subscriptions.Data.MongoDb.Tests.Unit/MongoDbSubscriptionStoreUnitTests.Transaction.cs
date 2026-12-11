using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Domain.Failures;
using MsgHatch.Subscriptions.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Subscriptions.Data.MongoDb.Tests.Unit;

/// <summary>
/// The transaction of a write (C-5 of D385): the check of the server type with <c>hello</c>, and the guard document, the
/// rule check, and the write in one session. The doubled session runs the callback of the transaction one time.
/// </summary>
public sealed partial class MongoDbSubscriptionStoreUnitTests
{
    private const string _guards = "MsgHatchSubscriptionGuard";

    private const string _replicaSet = "{ isWritablePrimary: true, setName: 'rs0' }";

    private const string _standalone = "{ isWritablePrimary: true }";

    public static TheoryData<string, string, int?, int> ServerTypeRows => new()
    {
        { "a standalone server", _standalone, 503, 0 },
        { "a replica set", _replicaSet, null, 1 },
        { "a router of a sharded cluster", "{ isWritablePrimary: true, msg: 'isdbgrid' }", null, 1 },
        { "a load balancer", "{ isWritablePrimary: true, serviceId: ObjectId('000000000000000000000001') }", null, 1 },
    };

    public static TheoryData<string, string, int> HelloCountRows => new()
    {
        { "a standalone server", _standalone, 2 },
        { "a replica set", _replicaSet, 1 },
    };

    [Theory]
    [MemberData(nameof(ServerTypeRows))]
    public async Task AddAsync_ServerTypeOfTheHelloReply_StartsATransactionOnlyWithTransactions_D385(
        string row, string hello, int? expectedCode, int expectedSessions)
    {
        // Arrange
        ServerReplies(hello);

        // Act
        var error = await Store().AddAsync(Scenario.S6, Ct);

        // Assert
        Assert.Equal(
            (row, expectedCode, expectedSessions),
            (row, error?.Type.Code, _database.Database.Client.ReceivedCalls().Count(static call => call.GetMethodInfo().Name == nameof(IMongoClient.StartSessionAsync))));
    }

    [Theory]
    [MemberData(nameof(HelloCountRows))]
    public async Task AddAsync_TwoWrites_AsksTheServerAgainOnlyAfterAReplyWithNoTransactions_D385(string row, string hello, int expectedHellos)
    {
        // Arrange
        ServerReplies(hello);
        var store = Store();
        await store.AddAsync(Scenario.S6, Ct);

        // Act
        await store.AddAsync(Scenario.S6, Ct);

        // Assert
        Assert.Equal((row, expectedHellos), (row, _database.Database.ReceivedCalls().Count(static call => call.GetMethodInfo().Name == nameof(IMongoDatabase.RunCommandAsync))));
    }

    [Fact]
    public async Task AddAsync_ReplicaSet_CountsTheWriteInTheGuardDocumentBeforeTheRuleCheckAndTheInsertInOneSession_D385()
    {
        // Arrange
        var session = ServerReplies(_replicaSet);
        var guard = BsonDocument.Parse("{ _id: { tenant: null, type: 'B', level: 'User', company: null, user: '1' } }").ToJson();
        var guards = _database.Collection(_guards);
        var subscriptions = _database.Collection(_subscriptions);

        // Act
        var error = await Store().AddAsync(Scenario.S6, Ct);

        // Assert
        Assert.Null(error);
        Received.InOrder(() =>
        {
            guards.UpdateOneAsync(
                session,
                Arg.Is<FilterDefinition<BsonDocument>>(filter => DoubledDatabase.Rendered(filter).ToJson() == guard),
                Arg.Any<UpdateDefinition<BsonDocument>>(),
                Arg.Is<UpdateOptions>(static options => options.IsUpsert),
                Arg.Any<CancellationToken>());
            subscriptions.CountDocumentsAsync(session, Arg.Any<FilterDefinition<BsonDocument>>(), Arg.Any<CountOptions>(), Arg.Any<CancellationToken>());
            subscriptions.InsertOneAsync(session, Arg.Any<BsonDocument>(), Arg.Any<InsertOneOptions>(), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task AddAsync_ReplicaSet_RunsTheTransactionWithTheMajorityAndTheWriteTimeout_D536()
    {
        // Arrange
        var session = ServerReplies(_replicaSet);

        // Act
        await Store().AddAsync(Scenario.S6, Ct);

        // Assert
        Assert.Equal(DoubledDatabase.MajorityWithTheWriteTimeout, TransactionOptionsOf(session).WriteConcern);
    }

    [Fact]
    public async Task UpdateAsync_ReplicaSet_RunsTheTransactionWithTheMajorityAndTheWriteTimeout_D536()
    {
        // Arrange
        var session = ServerReplies(_replicaSet);

        // Act
        await Store().UpdateAsync(Scenario.S6, expectedRevision: 1, Ct);

        // Assert
        Assert.Equal(DoubledDatabase.MajorityWithTheWriteTimeout, TransactionOptionsOf(session).WriteConcern);
    }

    /// <summary>The options that the one transaction of the session got.</summary>
    private static TransactionOptions TransactionOptionsOf(IClientSessionHandle session) =>
        Assert.IsType<TransactionOptions>(
            Assert.Single(session.ReceivedCalls(), static call => call.GetMethodInfo().Name == nameof(IClientSessionHandle.WithTransactionAsync)).GetArguments()[1]);

    /// <summary>Makes <c>hello</c> give the reply, and the session run the callback of its transaction with itself.</summary>
    private IClientSessionHandle ServerReplies(string hello)
    {
        _database.Database.RunCommandAsync(Arg.Any<Command<BsonDocument>>(), Arg.Any<ReadPreference>(), Arg.Any<CancellationToken>())
            .Returns(_ => BsonDocument.Parse(hello));
        var session = Substitute.For<IClientSessionHandle>();
        session.WithTransactionAsync(Arg.Any<Func<IClientSessionHandle, CancellationToken, Task<Failure?>>>(), Arg.Any<TransactionOptions>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<Func<IClientSessionHandle, CancellationToken, Task<Failure?>>>(0)(session, Ct));
        _database.Database.Client.StartSessionAsync(Arg.Any<ClientSessionOptions>(), Arg.Any<CancellationToken>()).Returns(session);
        return session;
    }
}
