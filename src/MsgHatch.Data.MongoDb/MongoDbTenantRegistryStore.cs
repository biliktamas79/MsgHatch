using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Data.MongoDb;

/// <summary>
/// The tenant registry on MongoDB (D391, section 4.26): one document of <c>MsgHatchTenantEntry</c> for each tenant, with
/// the tenant id as <c>_id</c>, so a lookup uses the index of <c>_id</c>. A new entry is an insert, and an id that is
/// already stored gives <see cref="FailureTypes.Conflict"/>. A change is a replace with the expected revision, and no matched
/// document gives <see cref="FailureTypes.Conflict"/>.
/// </summary>
public sealed class MongoDbTenantRegistryStore : ITenantRegistryStore
{
    /// <summary>The name of the collection of the tenants.</summary>
    public const string TenantEntryCollectionName = "MsgHatchTenantEntry";

    private const string _id = "_id";
    private const string _revision = "revision";

    private static readonly FilterDefinitionBuilder<BsonDocument> _filter = Builders<BsonDocument>.Filter;

    private readonly MongoDbStorage _tenants;

    /// <summary>Makes the store on a database.</summary>
    /// <param name="database">The database of the stores.</param>
    /// <param name="writeTimeout">The time that the server waits for the majority to confirm a write, from 1 second to 10 minutes.</param>
    public MongoDbTenantRegistryStore(IMongoDatabase database, TimeSpan writeTimeout) =>
        _tenants = new MongoDbStorage(database, writeTimeout, TenantEntryCollectionName, indexes: []);

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<TenantEntry>>> GetTenantsAsync(CancellationToken ct) =>
        _tenants.RunAsync<IReadOnlyList<TenantEntry>>(
            async () =>
            {
                var documents = await _tenants.Documents.Find(_filter.Empty).ToListAsync(ct);
                return FailureOr<IReadOnlyList<TenantEntry>>.ForValue(
                    [.. documents.Select(EntryOf).OrderBy(static entry => entry.Tenant.Value, StringComparer.Ordinal)]);
            },
            ct);

    /// <inheritdoc />
    public ValueTask<FailureOr<TenantEntry?>> GetTenantAsync(TenantId tenant, CancellationToken ct) =>
        _tenants.RunAsync<TenantEntry?>(
            async () =>
            {
                var document = await _tenants.Documents.Find(_filter.Eq(_id, tenant.Value)).FirstOrDefaultAsync(ct);
                return FailureOr<TenantEntry?>.ForValue(document is null ? null : EntryOf(document));
            },
            ct);

    /// <inheritdoc />
    public ValueTask<Failure?> SaveTenantAsync(TenantEntry entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var document = new BsonDocument
        {
            { _id, entry.Tenant.Value },
            { "displayName", BsonDocuments.Text(entry.DisplayName) },
            { "description", BsonDocuments.Text(entry.Description) },
            { _revision, entry.Revision },
            { "lastModifiedAtUtc", BsonDocuments.Time(entry.LastModifiedAtUtc) },
        };
        return _tenants.RunAsync(
            async () =>
            {
                if (entry.Revision == 1)
                {
                    try
                    {
                        await _tenants.Documents.InsertOneAsync(document, cancellationToken: ct);
                        return null;
                    }
                    catch (MongoException exception) when (MongoDbStorage.IsDuplicateKey(exception))
                    {
                        return StoredRevisionIsNotThePrevious();
                    }
                }

                var replaced = await _tenants.Documents.ReplaceOneAsync(
                    _filter.And(_filter.Eq(_id, entry.Tenant.Value), _filter.Eq(_revision, entry.Revision - 1)), document, cancellationToken: ct);
                return replaced.MatchedCount == 1 ? null : StoredRevisionIsNotThePrevious();
            },
            ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> DeleteTenantAsync(TenantId tenant, CancellationToken ct) =>
        _tenants.RunAsync(
            async () =>
            {
                await _tenants.Documents.DeleteOneAsync(_filter.Eq(_id, tenant.Value), ct);
                return (Failure?)null;
            },
            ct);

    private static Failure StoredRevisionIsNotThePrevious() =>
        new(FailureTypes.Conflict, "The save of a tenant needs the stored revision one less than the revision of the entry, and another writer saved or deleted the tenant first. Read the tenant again, and save the change on its stored revision.");

    /// <exception cref="ArgumentException">The document has an invalid tenant id.</exception>
    /// <exception cref="InvalidCastException">A field has another BSON type.</exception>
    private static TenantEntry EntryOf(BsonDocument document) =>
        new()
        {
            Tenant = new TenantId(document[_id].AsString),
            DisplayName = BsonDocuments.NullableTextOf(document["displayName"]),
            Description = BsonDocuments.NullableTextOf(document["description"]),
            Revision = document[_revision].AsInt32,
            LastModifiedAtUtc = BsonDocuments.TimeOf(document["lastModifiedAtUtc"]),
        };
}
