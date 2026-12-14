using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Data.MongoDb.DependencyInjection;
using MsgHatch.Data.MongoDb.Tests.Integration.TestTypes;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Tests.Unit.Contracts;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using static MsgHatch.Data.MongoDb.Tests.Integration.TestTypes.SignalWatch;

namespace MsgHatch.Data.MongoDb.Tests.Integration;

/// <summary>
/// The MongoDB change stream signal (D303): the use cases of each signal, and the wake of a wait by an insert of a store
/// on the same database. Each test has its own database, so no insert of another test reaches its watch.
/// </summary>
public sealed class MongoDbDispatchSignalIntegTests : DispatchSignalTestsBase<IDispatchSignal>, IDisposable
{
    private const int _watchBroken = 2800;
    private const int _watchWorksAgain = 2801;

    private const string _signalCollection = "msghatch_signals";

    private static readonly DispatchTopic _topic = DispatchTopic.ForChannel(TestChannel.Id);

    private readonly string _connectionString;
    private readonly TestDatabase _database;
    private readonly WaitRecordingTimeProvider _time;
    private readonly DispatchSignalHost _host;

    public MongoDbDispatchSignalIntegTests(MongoDbFixture server)
        : this(server.ConnectionString, server.Database($"signal{Guid.NewGuid():N}"[..18]), new WaitRecordingTimeProvider())
    {
    }

    private MongoDbDispatchSignalIntegTests(string connectionString, TestDatabase database, WaitRecordingTimeProvider time)
        : this(connectionString, database, time, HostOn(connectionString, database.Database.DatabaseNamespace.DatabaseName, time))
    {
    }

    private MongoDbDispatchSignalIntegTests(string connectionString, TestDatabase database, WaitRecordingTimeProvider time, DispatchSignalHost host)
        : base(host.Signal) =>
        (_connectionString, _database, _time, _host) = (connectionString, database, time, host);

    public static TheoryData<string, string, BsonDocument, string> DocumentThatIsNoTopicRows => new()
    {
        { "a notification of an unknown topic", _signalCollection, ANotificationOfAnotherSignal("unknown"), "unknown" },
        { "a notification of a channel name that is not valid", _signalCollection, ANotificationOfAnotherSignal("outbox:not valid"), "outbox:not valid" },
        { "an outgoing message of a channel name that is not valid", MongoDbOutboxStore.CollectionName, AnOutboxDocument("not valid"), "outbox:not valid" },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task WaitAsync_ReceivedMessageThatTheInboxStoreOfAnotherHostAdds_CompletesTheInboxWait()
    {
        // Arrange
        await OpenTheWatchAsync();
        var store = new MongoDbInboxStore(_database.Database, TestDatabase.WriteTimeout, new MsgHatchJson(TestContentTypes.ARegistry())).For(TenantKey.None);
        var wait = Signal.WaitAsync(DispatchTopic.Inbox, Ct);

        // Act
        await store.AddAsync(TestMessages.AReceivedMessage(new TestEvent("text")), Ct);

        // Assert
        Assert.Null(await CompletedAsync(wait));
    }

    [Fact]
    public async Task WaitAsync_OutgoingMessageThatTheOutboxStoreOfAnotherHostAdds_CompletesOnlyTheWaitOfItsChannel()
    {
        // Arrange
        await OpenTheWatchAsync();
        var store = new MongoDbOutboxStore(_database.Database, TestDatabase.WriteTimeout, new MsgHatchJson(TestContentTypes.ARegistry())).For(TenantKey.None);
        var wait = Signal.WaitAsync(_topic, Ct);
        var otherChannel = Signal.WaitAsync(DispatchTopic.ForChannel(TestChannel.SecondId), Ct).AsTask();
        var inbox = Signal.WaitAsync(DispatchTopic.Inbox, Ct).AsTask();

        // Act
        await store.AddAsync([TestMessages.AnOutgoingMessage(channel: TestChannel.Id)], Ct);

        // Assert
        Assert.Null(await CompletedAsync(wait));
        await WaitUntilTheWatchHandledTheChangesBeforeAsync();
        Assert.Equal((false, false), (otherChannel.IsCompleted, inbox.IsCompleted));
    }

    [Fact]
    public async Task WaitAsync_UpdateOfAMessageOrInsertIntoAnotherCollection_DoesNotCompleteTheWait()
    {
        // Arrange
        await OpenTheWatchAsync();
        await Collection(MongoDbOutboxStore.CollectionName).InsertOneAsync(AnOutboxDocument(TestChannel.Id.Name), cancellationToken: Ct);
        await Collection(MongoDbInboxStore.CollectionName).InsertOneAsync(new BsonDocument("text", "first"), cancellationToken: Ct);
        Assert.Null(await CompletedAsync(Signal.WaitAsync(_topic, Ct)));
        Assert.Null(await CompletedAsync(Signal.WaitAsync(DispatchTopic.Inbox, Ct)));
        var wait = Signal.WaitAsync(_topic, Ct).AsTask();
        var inbox = Signal.WaitAsync(DispatchTopic.Inbox, Ct).AsTask();

        // Act
        await Collection(MongoDbOutboxStore.CollectionName).UpdateManyAsync(
            FilterDefinition<BsonDocument>.Empty, new BsonDocument("$set", new BsonDocument("note", "changed")), cancellationToken: Ct);
        await Collection(MongoDbInboxStore.CollectionName).UpdateManyAsync(
            FilterDefinition<BsonDocument>.Empty, new BsonDocument("$set", new BsonDocument("note", "changed")), cancellationToken: Ct);
        await Collection(MongoDbOutboxStore.ChannelStateCollectionName).InsertOneAsync(AnOutboxDocument(TestChannel.Id.Name), cancellationToken: Ct);
        await Collection("Other").InsertOneAsync(AnOutboxDocument(TestChannel.Id.Name), cancellationToken: Ct);

        // Assert
        await WaitUntilTheWatchHandledTheChangesBeforeAsync();
        Assert.Equal((false, false), (wait.IsCompleted, inbox.IsCompleted));
    }

    [Fact]
    public async Task WaitAsync_WatchEndsWithTheDropOfTheDatabase_ReturnsUnavailableForTheWaitingLoopAndAtOnceForTheNextWait()
    {
        // Arrange
        await OpenTheWatchAsync();
        var waiting = Signal.WaitAsync(_topic, Ct);

        // Act
        await _database.Database.Client.DropDatabaseAsync(_database.Database.DatabaseNamespace.DatabaseName, Ct);

        // Assert
        Assert.Equal(FailureTypes.Unavailable, (await CompletedAsync(waiting))?.Type);
        var next = Signal.WaitAsync(_topic, Ct);
        Assert.True(next.IsCompleted);
        Assert.Equal(FailureTypes.Unavailable, (await next)?.Type);
        Assert.Equal([(_watchBroken, LogLevel.Warning)], [.. _host.LogRecords.Select(static record => (record.Id.Id, record.Level))]);
    }

    [Fact]
    public async Task WaitAsync_PauseAfterTheWatchEnds_OpensTheWatchAgainAndLogsOneInformation()
    {
        // Arrange
        await OpenTheWatchAsync();
        var waiting = Signal.WaitAsync(_topic, Ct);
        await _database.Database.Client.DropDatabaseAsync(_database.Database.DatabaseNamespace.DatabaseName, Ct);
        await CompletedAsync(waiting);
        var pause = await _time.NextWaitAsync();

        // Act
        _time.Advance(pause);

        // Assert
        await OpenTheWatchAsync();
        var wait = Signal.WaitAsync(_topic, Ct);
        await Collection(MongoDbOutboxStore.CollectionName).InsertOneAsync(AnOutboxDocument(TestChannel.Id.Name), cancellationToken: Ct);
        Assert.Null(await CompletedAsync(wait));
        Assert.Equal(
            [(_watchBroken, LogLevel.Warning), (_watchWorksAgain, LogLevel.Information)],
            [.. _host.LogRecords.Select(static record => (record.Id.Id, record.Level))]);
    }

    [Fact]
    public async Task WaitAsync_ServerThatTheDriverCannotReach_ReturnsUnavailableAndLogsOneWarningForTwoFailedOpens()
    {
        // Arrange
        using var host = HostOn(UnreachableServer.ConnectionString, UnreachableServer.DatabaseName, _time);
        var signal = host.Signal;

        // Act
        var error = await CompletedAsync(signal.WaitAsync(_topic, Ct));

        // Assert
        Assert.Equal(FailureTypes.Unavailable, error?.Type);
        Assert.Equal(FailureTypes.Unavailable, (await signal.WaitAsync(_topic, Ct))?.Type);
        _time.Advance(await _time.NextWaitAsync());
        await _time.NextWaitAsync();
        var warning = Assert.Single(host.LogRecords);
        Assert.Equal((_watchBroken, LogLevel.Warning, true), (warning.Id.Id, warning.Level, warning.Exception is TimeoutException));
    }

    [Fact]
    public async Task WaitAsync_NotificationOfAnotherSignalOnTheDatabase_CompletesTheWait()
    {
        // Arrange
        using var otherHost = HostOn(_connectionString, _database.Database.DatabaseNamespace.DatabaseName, _time);
        var other = otherHost.Signal;
        await OpenTheWatchAsync();
        var wait = Signal.WaitAsync(_topic, Ct);

        // Act
        await other.NotifyAsync(_topic, Ct);

        // Assert
        Assert.Null(await CompletedAsync(wait));
    }

    [Fact]
    public async Task DisposeAsync_RightAfterANotification_InsertsTheNotificationForTheOtherSignal_D467()
    {
        // Arrange
        var notifier = HostOn(_connectionString, _database.Database.DatabaseNamespace.DatabaseName, _time);
        await OpenTheWatchAsync();
        var wait = Signal.WaitAsync(_topic, Ct);
        await notifier.Signal.NotifyAsync(_topic, Ct);

        // Act
        await notifier.DisposeAsync();

        // Assert
        Assert.Null(await CompletedAsync(wait));
    }

    [Theory]
    [InlineData("no notification waits for its insert", false)]
    [InlineData("a notification waits for its insert", true)]
    public async Task DisposeAsync_ServerThatStopsAnswering_EndsWithinTheInsertLimitOfTwoSeconds_D467(string row, bool aNotificationWaits)
    {
        // Arrange
        var url = new MongoUrlBuilder(_connectionString);
        using var forwarder = new TcpForwarder(url.Server.Host, url.Server.Port);
        (url.Server, url.DirectConnection, url.ReplicaSetName) = (new MongoServerAddress("127.0.0.1", forwarder.Port), true, null);
        var relayed = url.ToMongoUrl().Url; // ToString of MongoDB.Driver 3.14.1 or later writes <redacted> for the user and the password
        await using var host = new DispatchSignalHost(TestHost.CreateServices(TimeProvider.System), builder => builder
            .UseMongoDbStores(options => (options.ConnectionString, options.DatabaseName) = (relayed, _database.Database.DatabaseNamespace.DatabaseName))
            .UseMongoDbDispatchSignal());
        await SignalWatch.OpenAsync(host.Signal, _database);
        forwarder.Pause(); // the server stops answering, and each socket stays open
        if (aNotificationWaits)
        {
            await host.Signal.NotifyAsync(_topic, Ct);
        }

        var start = TimeProvider.System.GetTimestamp();

        // Act
        await host.DisposeAsync().AsTask().WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        var elapsed = TimeProvider.System.GetElapsedTime(start);
        Assert.True(elapsed <= TimeSpan.FromSeconds(4), $"{row}: the dispose took {elapsed.TotalMilliseconds:F0} ms.");
    }

    [Theory]
    [MemberData(nameof(DocumentThatIsNoTopicRows))]
    public async Task WaitAsync_InsertOfADocumentThatIsNoTopic_DoesNotCompleteTheWaitOfItsName_F8(
        string row, string collection, BsonDocument document, string topicName)
    {
        // Arrange
        await OpenTheWatchAsync();
        var wait = Signal.WaitAsync(new DispatchTopic(topicName), Ct).AsTask();

        // Act
        await Collection(collection).InsertOneAsync(document, cancellationToken: Ct);

        // Assert
        await WaitUntilTheWatchHandledTheChangesBeforeAsync();
        Assert.False(wait.IsCompleted, row);
    }

    [Fact]
    public async Task WaitAsync_OwnNotificationInTheSignalCollection_DoesNotCompleteASecondWait()
    {
        // Arrange
        await OpenTheWatchAsync();
        await Signal.NotifyAsync(_topic, Ct);
        Assert.Null(await CompletedAsync(Signal.WaitAsync(_topic, Ct)));
        await StoredSignalsAsync(count: 1);
        var second = Signal.WaitAsync(_topic, Ct).AsTask();

        // Act
        await WaitUntilTheWatchHandledTheChangesBeforeAsync();

        // Assert
        Assert.False(second.IsCompleted);
    }

    [Fact]
    public async Task NotifyAsync_FirstNotification_InsertsTheTopicWithTheTimeIntoACollectionWithATtlIndexOfOneMinute()
    {
        // Act
        await Signal.NotifyAsync(_topic, Ct);

        // Assert
        var signal = Assert.Single(await StoredSignalsAsync(count: 1));
        Assert.Equal(_topic.Name, signal["topic"].AsString);
        Assert.Equal(TestHost.Start.UtcDateTime, signal["createdAtUtc"].ToUniversalTime());
        var indexes = await (await Collection(_signalCollection).Indexes.ListAsync(Ct)).ToListAsync(Ct);
        Assert.Contains(
            indexes,
            static index => index["key"] == new BsonDocument("createdAtUtc", 1) && index.TryGetValue("expireAfterSeconds", out var ttl) && ttl.ToInt32() == 60);
    }

    [Fact]
    public async Task NotifyAsync_AfterAnInsertOfANotificationThatFailed_ReturnsUnavailable()
    {
        // Arrange
        using var host = HostOn(UnreachableServer.ConnectionString, UnreachableServer.DatabaseName, _time);
        var signal = host.Signal;

        // Act
        var first = await signal.NotifyAsync(_topic, Ct);
        var error = await NotifyUntilAnErrorAsync(signal);

        // Assert
        Assert.Equal((null, FailureTypes.Unavailable), (first?.Type, error.Type));
    }

    private static DispatchSignalHost HostOn(string connectionString, string databaseName, WaitRecordingTimeProvider time) =>
        new(TestHost.CreateServices(time), builder => builder
            .UseMongoDbStores(options => (options.ConnectionString, options.DatabaseName) = (connectionString, databaseName))
            .UseMongoDbDispatchSignal());

    /// <summary>
    /// Notifies until a notification returns an error. The signal inserts the notifications in the background, and only the
    /// result of the next notification shows that an insert failed.
    /// </summary>
    private static async Task<Failure> NotifyUntilAnErrorAsync(IDispatchSignal signal)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(Ct, hang.Token);
        Failure? error;
        while ((error = await signal.NotifyAsync(_topic, guard.Token)) is null)
        {
            await Task.Delay(OneTry, TimeProvider.System, guard.Token);
        }

        return error;
    }

    private IMongoCollection<BsonDocument> Collection(string name) => _database.Collection(name);

    private static BsonDocument ANotificationOfAnotherSignal(string topic) => new() { { "topic", topic }, { "sender", "another signal" } };

    /// <summary>Waits until the signal collection holds a number of documents, because a signal inserts them in the background.</summary>
    private async Task<List<BsonDocument>> StoredSignalsAsync(int count)
    {
        using var hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(Ct, hang.Token);
        var signals = await _database.DocumentsAsync(_signalCollection, guard.Token);
        while (signals.Count < count)
        {
            await Task.Delay(OneTry, TimeProvider.System, guard.Token);
            signals = await _database.DocumentsAsync(_signalCollection, guard.Token);
        }

        return signals;
    }

    private Task OpenTheWatchAsync() => SignalWatch.OpenAsync(Signal, _database);

    /// <summary>
    /// Waits until the watch handled each change before this call: the watch handles the changes in their order, so the
    /// wake of the warm-up channel by a new insert comes after them.
    /// </summary>
    private async Task WaitUntilTheWatchHandledTheChangesBeforeAsync()
    {
        var wait = Signal.WaitAsync(WarmUp, Ct);
        await SignalWatch.InsertIntoTheWarmUpChannelAsync(_database, Ct);
        Assert.Null(await CompletedAsync(wait));
    }
}
