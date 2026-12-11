using System.Collections.Concurrent;
using System.Text.Json;
using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Data.MongoDb;

/// <summary>
/// The boundary of the database operations of a MongoDB store on one collection. Before its first operation, it creates
/// the indexes of the collection, one time for each database in the process. So a collection that a person drops while
/// the process runs comes back with no index but <c>_id_</c>, and gets its indexes at the next start (F-9 of D385). An
/// operation returns a <see cref="Failure"/> in place of an exception: a refused permission or login gives
/// <see cref="FailureTypes.Rejected"/>, a document that the validator of the collection refuses gives
/// <see cref="FailureTypes.ValidationFailed"/>, and each other server failure gives <see cref="FailureTypes.Unavailable"/> (F-10 of
/// D385). A stored value that a person changed into an invalid value gives <see cref="FailureTypes.SerializationFailed"/>, and
/// a cancelled token gives <see cref="FailureTypes.OperationCancelled"/>.
/// </summary>
internal sealed class MongoDbStorage
{
    private const int _unauthorized = 13;
    private const int _authenticationFailed = 18;
    private const int _documentValidationFailure = 121;

    private static readonly TimeSpan _shortestWriteTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _longestWriteTimeout = TimeSpan.FromMinutes(10);

    private static readonly ConcurrentDictionary<string, Task> _indexedCollections = new(StringComparer.Ordinal);

    private readonly IReadOnlyList<CreateIndexModel<BsonDocument>> _indexes;
    private readonly string _indexKey;

    /// <summary>Makes the boundary of one collection.</summary>
    /// <param name="database">The database.</param>
    /// <param name="writeTimeout">The time that the server waits for the majority to confirm a write, from 1 second to 10 minutes.</param>
    /// <param name="collection">The name of the collection.</param>
    /// <param name="indexes">The indexes of the collection.</param>
    /// <exception cref="ArgumentOutOfRangeException">The write timeout is outside its range.</exception>
    public MongoDbStorage(IMongoDatabase database, TimeSpan writeTimeout, string collection, IReadOnlyList<CreateIndexModel<BsonDocument>> indexes)
    {
        ArgumentNullException.ThrowIfNull(database);
        RequireAWriteTimeoutInTheRange(writeTimeout);
        Database = database;
        Documents = CollectionOf(database, writeTimeout, collection);
        _indexes = indexes;
        _indexKey = $"{string.Join(',', database.Client.Settings.Servers)}/{database.DatabaseNamespace.DatabaseName}.{collection}";
    }

    public IMongoDatabase Database { get; }

    public IMongoCollection<BsonDocument> Documents { get; }

    /// <summary>
    /// A collection of the stores with the read preference <c>Primary</c> and the write concern <c>WMajority</c> with the
    /// write timeout, whatever the client of the host sets (F-1 of D385, D536). So a claim reads the state of the last
    /// write, and a write gives its counts: a write with no acknowledgement gives none, and a read of a secondary can be
    /// behind. A write that the majority does not confirm in the write timeout gives a write concern error, and not a wait
    /// with no end.
    /// </summary>
    public static IMongoCollection<BsonDocument> CollectionOf(IMongoDatabase database, TimeSpan writeTimeout, string name) =>
        database.GetCollection<BsonDocument>(name, new MongoCollectionSettings { ReadPreference = ReadPreference.Primary, WriteConcern = WriteConcernOf(writeTimeout) });

    /// <summary>The write concern <c>WMajority</c> with the write timeout, also for the transaction of a store (D536).</summary>
    public static WriteConcern WriteConcernOf(TimeSpan writeTimeout) => WriteConcern.WMajority.With(wTimeout: writeTimeout);

    public async ValueTask<FailureOr<T>> RunAsync<T>(Func<ValueTask<FailureOr<T>>> operation, CancellationToken ct)
    {
        try
        {
            await CreateIndexesOnceAsync(ct);
            return await operation();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new Failure(FailureTypes.OperationCancelled);
        }
        catch (Exception exception) when (ErrorOf(exception) is { } error)
        {
            return error;
        }
    }

    public async ValueTask<Failure?> RunAsync(Func<ValueTask<Failure?>> operation, CancellationToken ct)
    {
        var result = await RunAsync<bool>(async () => await operation() is { } error ? error : true, ct);
        return result.Failure;
    }

    /// <summary>
    /// The health check of the store of the collection (D441): it sends the command <c>ping</c>, and reads the collection with
    /// an <c>_id</c> filter that matches no document, because no <c>_id</c> is <c>MinKey</c>.
    /// </summary>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) =>
        RunAsync(
            async () =>
            {
                _ = await Database.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1), cancellationToken: ct);
                _ = await Documents.Find(Builders<BsonDocument>.Filter.Eq("_id", BsonMinKey.Value)).Limit(1).ToListAsync(ct);
                return (Failure?)null;
            },
            ct);

    /// <summary>Reads one stored document, and gives the error of that document in place of an exception.</summary>
    public static FailureOr<T> Read<T>(Func<FailureOr<T>> read)
    {
        try
        {
            return read();
        }
        catch (Exception exception) when (ErrorOf(exception) is { } error)
        {
            return error;
        }
    }

    /// <summary>
    /// Inserts the documents with one unordered <c>insertMany</c> and no transaction, and skips each document whose unique
    /// key is stored, so a second add of a key changes nothing, also from a parallel caller (D186).
    /// </summary>
    public static async Task InsertNewAsync(IMongoCollection<BsonDocument> documents, IReadOnlyList<BsonDocument> batch, CancellationToken ct)
    {
        try
        {
            await documents.InsertManyAsync(batch, new InsertManyOptions { IsOrdered = false }, ct);
        }
        catch (MongoException exception) when (IsDuplicateKey(exception))
        {
            return;
        }
    }

    /// <summary>Whether a write failed only because a document with the same unique key is stored.</summary>
    public static bool IsDuplicateKey(MongoException exception) => exception switch
    {
        MongoWriteException write => write.WriteError?.Category == ServerErrorCategory.DuplicateKey && write.WriteConcernError is null,
        MongoBulkWriteException bulk => bulk.WriteErrors.All(static error => error.Category == ServerErrorCategory.DuplicateKey)
            && bulk.WriteConcernError is null,
        _ => false,
    };

    private async Task CreateIndexesOnceAsync(CancellationToken ct)
    {
        if (_indexes.Count == 0)
        {
            return;
        }

        var creation = _indexedCollections.GetOrAdd(_indexKey, static (_, storage) => storage.CreateIndexesAsync(), this);
        try
        {
            await creation.WaitAsync(ct);
        }
        catch when (creation.IsFaulted || creation.IsCanceled)
        {
            _indexedCollections.TryRemove(KeyValuePair.Create(_indexKey, creation));
            throw;
        }
    }

    private async Task CreateIndexesAsync() => await Documents.Indexes.CreateManyAsync(_indexes, CancellationToken.None);

    private static Failure? ErrorOf(Exception exception) => exception switch
    {
        MongoException mongo => new Failure(ErrorTypeOf(mongo), StoreErrorTexts.Of(exception, CodeOf(mongo)), exception),
        TimeoutException => new Failure(FailureTypes.Unavailable, StoreErrorTexts.Of(exception), exception),
        JsonException json => new Failure(FailureTypes.SerializationFailed, StoreErrorTexts.OfJson(json), exception),
        FormatException or ArgumentException or InvalidCastException or KeyNotFoundException or BsonException =>
            new Failure(FailureTypes.SerializationFailed, StoreErrorTexts.Of(exception), exception),
        _ => null,
    };

    /// <summary>The permanent error types of the codes that no retry fixes, so the dispatcher does not try them again (D322).</summary>
    private static FailureType ErrorTypeOf(MongoException exception) => exception is MongoAuthenticationException
        ? FailureTypes.Rejected
        : CodeOf(exception) switch
        {
            _unauthorized or _authenticationFailed => FailureTypes.Rejected,
            _documentValidationFailure => FailureTypes.ValidationFailed,
            _ => FailureTypes.Unavailable,
        };

    /// <summary>
    /// The code of an error. A write concern error has its code in <c>writeConcernError</c>: the reply of a command has no
    /// code of its own, and a write exception has no write error then (D536).
    /// </summary>
    private static int? CodeOf(MongoException exception) => exception switch
    {
        MongoWriteConcernException concern => CodeOfTheWriteConcernErrorIn(concern.Result),
        MongoCommandException command => command.Code,
        MongoWriteException write => write.WriteError?.Code ?? write.WriteConcernError?.Code,
        MongoBulkWriteException { WriteErrors: [var first, ..] } => first.Code,
        MongoBulkWriteException bulk => bulk.WriteConcernError?.Code,
        _ => null,
    };

    private static int? CodeOfTheWriteConcernErrorIn(BsonDocument? reply) =>
        reply is not null && reply.TryGetValue("writeConcernError", out var error) && error is BsonDocument { } document
            && document.TryGetValue("code", out var code) && code.IsNumeric
            ? code.ToInt32()
            : null;

    private static void RequireAWriteTimeoutInTheRange(TimeSpan writeTimeout)
    {
        if (writeTimeout < _shortestWriteTimeout || writeTimeout > _longestWriteTimeout)
        {
            throw new ArgumentOutOfRangeException(
                nameof(writeTimeout), writeTimeout, $"writeTimeout must be from {_shortestWriteTimeout:c} to {_longestWriteTimeout:c}. It is {writeTimeout:c}.");
        }
    }
}
