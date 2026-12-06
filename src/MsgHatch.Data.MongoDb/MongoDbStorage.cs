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
/// operation returns an <see cref="Error"/> in place of an exception: a refused permission or login gives
/// <see cref="Errors.Rejected"/>, a document that the validator of the collection refuses gives
/// <see cref="Errors.ValidationFailed"/>, and each other server failure gives <see cref="Errors.Unavailable"/> (F-10 of
/// D385). A stored value that a person changed into an invalid value gives <see cref="Errors.SerializationFailed"/>, and
/// a cancelled token gives <see cref="Errors.OperationCancelled"/>.
/// </summary>
internal sealed class MongoDbStorage
{
    private const int _unauthorized = 13;
    private const int _authenticationFailed = 18;
    private const int _documentValidationFailure = 121;

    private static readonly ConcurrentDictionary<string, Task> _indexedCollections = new(StringComparer.Ordinal);

    private readonly IReadOnlyList<CreateIndexModel<BsonDocument>> _indexes;
    private readonly string _indexKey;

    /// <summary>Makes the boundary of one collection.</summary>
    /// <param name="database">The database.</param>
    /// <param name="collection">The name of the collection.</param>
    /// <param name="indexes">The indexes of the collection.</param>
    public MongoDbStorage(IMongoDatabase database, string collection, IReadOnlyList<CreateIndexModel<BsonDocument>> indexes)
    {
        ArgumentNullException.ThrowIfNull(database);
        Database = database;
        Documents = CollectionOf(database, collection);
        _indexes = indexes;
        _indexKey = $"{string.Join(',', database.Client.Settings.Servers)}/{database.DatabaseNamespace.DatabaseName}.{collection}";
    }

    public IMongoDatabase Database { get; }

    public IMongoCollection<BsonDocument> Documents { get; }

    /// <summary>
    /// A collection of the stores with the read preference <c>Primary</c> and the write concern <c>WMajority</c>, whatever
    /// the client of the host sets (F-1 of D385). So a claim reads the state of the last write, and a write gives its
    /// counts: a write with no acknowledgement gives none, and a read of a secondary can be behind.
    /// </summary>
    public static IMongoCollection<BsonDocument> CollectionOf(IMongoDatabase database, string name) =>
        database.GetCollection<BsonDocument>(name, new MongoCollectionSettings { ReadPreference = ReadPreference.Primary, WriteConcern = WriteConcern.WMajority });

    public async ValueTask<ErrorOr<T>> RunAsync<T>(Func<ValueTask<ErrorOr<T>>> operation, CancellationToken ct)
    {
        try
        {
            await CreateIndexesOnceAsync(ct);
            return await operation();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new Error(Errors.OperationCancelled);
        }
        catch (Exception exception) when (ErrorOf(exception) is { } error)
        {
            return error;
        }
    }

    public async ValueTask<Error?> RunAsync(Func<ValueTask<Error?>> operation, CancellationToken ct)
    {
        var result = await RunAsync<bool>(async () => await operation() is { } error ? error : true, ct);
        return result.Error;
    }

    /// <summary>
    /// The health check of the store of the collection (D441): it sends the command <c>ping</c>, and reads the collection with
    /// an <c>_id</c> filter that matches no document, because no <c>_id</c> is <c>MinKey</c>.
    /// </summary>
    public ValueTask<Error?> CheckHealthAsync(CancellationToken ct) =>
        RunAsync(
            async () =>
            {
                _ = await Database.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1), cancellationToken: ct);
                _ = await Documents.Find(Builders<BsonDocument>.Filter.Eq("_id", BsonMinKey.Value)).Limit(1).ToListAsync(ct);
                return (Error?)null;
            },
            ct);

    /// <summary>Reads one stored document, and gives the error of that document in place of an exception.</summary>
    public static ErrorOr<T> Read<T>(Func<ErrorOr<T>> read)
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

    private static Error? ErrorOf(Exception exception) => exception switch
    {
        MongoException mongo => new Error(ErrorTypeOf(mongo), StoreErrorTexts.Of(exception, CodeOf(mongo)), exception),
        TimeoutException => new Error(Errors.Unavailable, StoreErrorTexts.Of(exception), exception),
        JsonException json => new Error(Errors.SerializationFailed, StoreErrorTexts.OfJson(json), exception),
        FormatException or ArgumentException or InvalidCastException or KeyNotFoundException or BsonException =>
            new Error(Errors.SerializationFailed, StoreErrorTexts.Of(exception), exception),
        _ => null,
    };

    /// <summary>The permanent error types of the codes that no retry fixes, so the dispatcher does not try them again (D322).</summary>
    private static ErrorType ErrorTypeOf(MongoException exception) => exception is MongoAuthenticationException
        ? Errors.Rejected
        : CodeOf(exception) switch
        {
            _unauthorized or _authenticationFailed => Errors.Rejected,
            _documentValidationFailure => Errors.ValidationFailed,
            _ => Errors.Unavailable,
        };

    private static int? CodeOf(MongoException exception) => exception switch
    {
        MongoCommandException command => command.Code,
        MongoWriteException write => write.WriteError?.Code,
        MongoBulkWriteException { WriteErrors: [var first, ..] } => first.Code,
        _ => null,
    };
}
