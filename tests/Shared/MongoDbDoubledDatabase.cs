using System.Collections.Concurrent;
using System.Net;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;
using MongoDB.Driver.Core.Connections;
using MongoDB.Driver.Core.Servers;
using NSubstitute;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// A database of test doubles for the unit tests of the MongoDB stores (D330). Each collection is an NSubstitute double, so
/// no call reaches a server, and no client starts a server monitor. Each instance has a database name of its own, because a
/// store creates the indexes of a collection one time for each database in the process. <c>Directory.Build.props</c> links
/// this file into the unit test projects of <c>MsgHatch.Data.MongoDb</c> and <c>MsgHatch.Subscriptions.Data.MongoDb</c>.
/// </summary>
internal sealed class DoubledDatabase
{
    private static readonly RenderArgs<BsonDocument> _renderArgs = new(BsonDocumentSerializer.Instance, BsonSerializer.SerializerRegistry);

    /// <summary>The time limit of a write that the stores of the unit tests get. It is not the default of the options.</summary>
    public static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(7);

    /// <summary>The write concern that each collection of a store gets: the majority, with <see cref="WriteTimeout"/>.</summary>
    public static readonly WriteConcern MajorityWithTheWriteTimeout = WriteConcern.WMajority.With(wTimeout: WriteTimeout);

    /// <summary>
    /// The write timeouts of the options and of the constructors: the name of the row, the value, and whether the range of 1
    /// second to 10 minutes refuses it. Zero is refused, because the server reads a <c>wtimeout</c> of 0 as no limit.
    /// </summary>
    public static TheoryData<string, TimeSpan, bool> WriteTimeoutRangeRows => new()
    {
        { "zero", TimeSpan.Zero, true },
        { "a negative value", TimeSpan.FromSeconds(-1), true },
        { "999 milliseconds", TimeSpan.FromMilliseconds(999), true },
        { "10 minutes plus 1 millisecond", TimeSpan.FromMinutes(10) + TimeSpan.FromMilliseconds(1), true },
        { "1 second", TimeSpan.FromSeconds(1), false },
        { "10 minutes", TimeSpan.FromMinutes(10), false },
    };

    private readonly ConcurrentDictionary<string, IMongoCollection<BsonDocument>> _collections = new(StringComparer.Ordinal);

    public DoubledDatabase()
    {
        var client = Substitute.For<IMongoClient>();
        client.Settings.Returns(new MongoClientSettings());
        Database = Substitute.For<IMongoDatabase>();
        Database.Client.Returns(client);
        Database.DatabaseNamespace.Returns(new DatabaseNamespace($"unit{Guid.NewGuid():N}"));
        Database.GetCollection<BsonDocument>(Arg.Any<string>(), Arg.Any<MongoCollectionSettings?>()).Returns(call => Collection(call.ArgAt<string>(0)));
    }

    public IMongoDatabase Database { get; }

    public IMongoCollection<BsonDocument> Collection(string name) => _collections.GetOrAdd(name, static _ => Substitute.For<IMongoCollection<BsonDocument>>());

    /// <summary>Makes each find of a collection give the documents, as one batch.</summary>
    public void Finds(string collection, params BsonDocument[] documents) =>
        Collection(collection)
            .FindAsync(Arg.Any<FilterDefinition<BsonDocument>>(), Arg.Any<FindOptions<BsonDocument, BsonDocument>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IAsyncCursor<BsonDocument>>(new DocumentCursor(documents)));

    /// <summary>Makes each aggregation of a collection give the documents, as one batch.</summary>
    public void Aggregates(string collection, params BsonDocument[] documents) =>
        Collection(collection)
            .AggregateAsync(Arg.Any<PipelineDefinition<BsonDocument, BsonDocument>>(), Arg.Any<AggregateOptions>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IAsyncCursor<BsonDocument>>(new DocumentCursor(documents)));

    /// <summary>The name, the read preference, and the write concern of each collection that the code got, in the order of the calls.</summary>
    public IReadOnlyList<(string Name, ReadPreference? ReadPreference, WriteConcern? WriteConcern)> CollectionsGot() =>
        [.. Database.ReceivedCalls()
            .Where(static call => call.GetMethodInfo().Name == nameof(IMongoDatabase.GetCollection))
            .Select(static call => call.GetArguments() is [string name, MongoCollectionSettings settings]
                ? (name, settings.ReadPreference, settings.WriteConcern)
                : ((string)call.GetArguments()[0]!, null, null))];

    /// <summary>The arguments of each call of a method of a collection, in the order of the calls.</summary>
    public IReadOnlyList<object?[]> CallsOf(string collection, string method) =>
        [.. Collection(collection).ReceivedCalls().Where(call => call.GetMethodInfo().Name == method).Select(static call => call.GetArguments())];

    /// <summary>The documents of each <c>InsertManyAsync</c> of a collection, in the order of the calls.</summary>
    public IReadOnlyList<IReadOnlyList<BsonDocument>> InsertsOf(string collection) =>
        [.. CallsOf(collection, nameof(IMongoCollection<>.InsertManyAsync)).Select(static arguments => (IReadOnlyList<BsonDocument>)[.. (IEnumerable<BsonDocument>)arguments[0]!])];

    /// <summary>The filter and the options of each <c>FindAsync</c> of a collection, in the order of the calls.</summary>
    public IReadOnlyList<(FilterDefinition<BsonDocument> Filter, FindOptions<BsonDocument, BsonDocument> Options)> FindsOf(string collection) =>
        [.. CallsOf(collection, nameof(IMongoCollection<>.FindAsync)).Select(static arguments =>
            ((FilterDefinition<BsonDocument>)arguments[0]!, (FindOptions<BsonDocument, BsonDocument>)arguments[1]!))];

    /// <summary>The stages of each <c>AggregateAsync</c> of a collection, in the order of the calls.</summary>
    public IReadOnlyList<IReadOnlyList<BsonDocument>> AggregationsOf(string collection) =>
        [.. CallsOf(collection, nameof(IMongoCollection<>.AggregateAsync)).Select(static arguments =>
            (IReadOnlyList<BsonDocument>)[.. ((PipelineDefinition<BsonDocument, BsonDocument>)arguments[0]!).Render(_renderArgs).Documents])];

    /// <summary>
    /// The exception that the driver gives for a command that the server applied, but that the majority did not confirm in
    /// the write timeout: the reply has the code in <c>writeConcernError</c>, and no code of its own.
    /// </summary>
    public static MongoWriteConcernException WriteConcernException(int code = 64) =>
        new(
            new ConnectionId(new ServerId(new ClusterId(), new DnsEndPoint("localhost", 27017))),
            "The majority did not confirm the write.",
            new WriteConcernResult(new BsonDocument
            {
                { "ok", 1 },
                { "writeConcernError", new BsonDocument { { "code", code }, { "codeName", "WriteConcernTimeout" }, { "errmsg", "waiting for replication timed out" } } },
            }));

    public static BsonDocument Rendered(FilterDefinition<BsonDocument> filter) => filter.Render(_renderArgs);

    public static BsonDocument Rendered(SortDefinition<BsonDocument> sort) => sort.Render(_renderArgs);

    public static BsonDocument Rendered(ProjectionDefinition<BsonDocument, BsonDocument> projection) => projection.Render(_renderArgs).Document;

    public static BsonDocument Rendered(UpdateDefinition<BsonDocument> update) => update.Render(_renderArgs).AsBsonDocument;

    /// <summary>The fields of the one <c>$set</c> stage of a pipeline update.</summary>
    public static BsonDocument SetStageOf(UpdateDefinition<BsonDocument> pipeline) =>
        Assert.Single(pipeline.Render(_renderArgs).AsBsonArray).AsBsonDocument["$set"].AsBsonDocument;

    /// <summary>A cursor of one batch.</summary>
    private sealed class DocumentCursor(IEnumerable<BsonDocument> documents) : IAsyncCursor<BsonDocument>
    {
        private bool _read;

        public IEnumerable<BsonDocument> Current => documents;

        public bool MoveNext(CancellationToken cancellationToken = default)
        {
            var first = !_read;
            _read = true;
            return first;
        }

        public Task<bool> MoveNextAsync(CancellationToken cancellationToken = default) => Task.FromResult(MoveNext(cancellationToken));

        public void Dispose()
        {
        }
    }
}
