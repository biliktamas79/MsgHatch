using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Data.MongoDb.DependencyInjection;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using MsgHatch.Tests.Shared;
using NSubstitute;

namespace MsgHatch.Data.MongoDb.Tests.Unit;

/// <summary>
/// The MongoDB change stream signal (D303) on a doubled database (D330): the end of its watch at the dispose (F-13). The
/// integration tests cover the notifications on a server.
/// </summary>
public sealed class MongoDbDispatchSignalUnitTests
{
    private static readonly DispatchTopic _topic = DispatchTopic.ForChannel(TestChannel.Id);

    private readonly DoubledDatabase _database = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DisposeAsync_WhileItWatches_ClosesTheChangeStream_F13()
    {
        // Arrange
        var changes = AWatchThatWaits();
        var host = HostOn(_database);
        await StartTheWatchAsync(host.GetRequiredService<IDispatchSignal>());
        await changes.Waiting.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        await host.DisposeAsync();

        // Assert
        await changes.Closed.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct); // the signal closes the cursor in the background, and does not wait for it (D467)
        Assert.True(changes.Closed.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task WaitAsync_SignalIsDisposedDuringTheWait_ReturnsUnavailable()
    {
        // Arrange
        var changes = AWatchThatWaits();
        var host = HostOn(_database);
        var wait = host.GetRequiredService<IDispatchSignal>().WaitAsync(_topic, Ct);
        await changes.Waiting.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        await host.DisposeAsync();

        // Assert
        Assert.Equal(Errors.Unavailable, (await wait.AsTask().WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct))?.Type);
    }

    [Fact]
    public async Task UseMongoDbDispatchSignal_WriteTimeoutOfTheOptions_ReachesTheCollectionOfTheSignal_D536()
    {
        // Arrange
        await using var host = HostOn(_database);

        // Act
        _ = host.GetRequiredService<IDispatchSignal>();

        // Assert
        Assert.Equal(
            [("msghatch_signals", ReadPreference.Primary, DoubledDatabase.MajorityWithTheWriteTimeout)],
            _database.CollectionsGot());
    }

    private ChangeStreamThatWaits AWatchThatWaits()
    {
        var changes = new ChangeStreamThatWaits();
        _database.Database
            .WatchAsync(Arg.Any<PipelineDefinition<ChangeStreamDocument<BsonDocument>, BsonDocument>>(), Arg.Any<ChangeStreamOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IChangeStreamCursor<BsonDocument>>(changes));
        return changes;
    }

    private static ServiceProvider HostOn(DoubledDatabase database)
    {
        var client = database.Database.Client;
        client.GetDatabase(Arg.Any<string>(), Arg.Any<MongoDatabaseSettings?>()).Returns(database.Database);
        var services = TestHost.CreateServices(TestHost.NewFakeTime());
        services.AddSingleton(client);
        services.AddMsgHatch()
            .UseMongoDbStores(options => (options.ConnectionString, options.DatabaseName, options.WriteTimeout) =
                ("mongodb://127.0.0.1:27017", database.Database.DatabaseNamespace.DatabaseName, DoubledDatabase.WriteTimeout))
            .UseMongoDbDispatchSignal();
        return services.Build();
    }

    /// <summary>Starts the watch: a wait with a cancelled token starts it, and returns at once.</summary>
    private static async Task StartTheWatchAsync(IDispatchSignal signal) => _ = await signal.WaitAsync(_topic, new CancellationToken(canceled: true));

    /// <summary>
    /// A change stream that waits for a change until its token cancels, and then needs a real time to end, as a getMore of a
    /// server does.
    /// </summary>
    private sealed class ChangeStreamThatWaits : IChangeStreamCursor<BsonDocument>
    {
        private static readonly TimeSpan _timeToEnd = TimeSpan.FromMilliseconds(100);

        private readonly TaskCompletionSource _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Waiting => _waiting.Task;

        public Task Closed => _closed.Task;

        public IEnumerable<BsonDocument> Current => [];

        public BsonDocument GetResumeToken() => [];

        public bool MoveNext(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public async Task<bool> MoveNextAsync(CancellationToken cancellationToken = default)
        {
            _waiting.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            await Task.Delay(_timeToEnd, TimeProvider.System, CancellationToken.None);
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }

        public void Dispose() => _closed.TrySetResult();
    }
}
