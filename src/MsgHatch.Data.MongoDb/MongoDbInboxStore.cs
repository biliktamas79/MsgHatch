using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;
using static MsgHatch.Data.MongoDb.MessageOperations;

namespace MsgHatch.Data.MongoDb;

/// <summary>
/// The inbox on MongoDB (section 4.5, D121): one document of the collection <c>MsgHatchInbox</c> for each received
/// message, converted from the JSON document of <see cref="MsgHatchJson"/> (D184), with each time as <c>{ d, t }</c>
/// (D185). The key of a document is its tenant and its id, with a unique index. It is the dispatch store of all
/// tenants, and <see cref="For"/> gives the tenant store of one key.
/// </summary>
public sealed class MongoDbInboxStore : IInboxDispatchStore, IInboxHousekeepingStore, IStoreHealthCheck
{
    /// <summary>The name of the collection.</summary>
    public const string CollectionName = "MsgHatchInbox";

    private static readonly FilterDefinitionBuilder<BsonDocument> _filter = Builders<BsonDocument>.Filter;

    private static readonly string[] _content = ["event"];

    private readonly MongoDbStorage _storage;
    private readonly MsgHatchJson _json;

    /// <summary>Makes the store on a database.</summary>
    /// <param name="database">The database of the stores.</param>
    /// <param name="writeTimeout">The time that the server waits for the majority to confirm a write, from 1 second to 10 minutes.</param>
    /// <param name="json">The serializer of the messages.</param>
    public MongoDbInboxStore(IMongoDatabase database, TimeSpan writeTimeout, MsgHatchJson json)
    {
        ArgumentNullException.ThrowIfNull(json);
        _storage = new MongoDbStorage(
            database,
            writeTimeout,
            CollectionName,
            [
                Index("UX_MsgHatchInbox_Key", new BsonDocument { { Tenant, 1 }, { MessageId, 1 } }, unique: true),
                DueIndex("IX_MsgHatchInbox_Due"),
                Index("IX_MsgHatchInbox_Created", new BsonDocument { { Tenant, 1 }, { CreatedAtTicks, 1 }, { MessageId, 1 } }),
                FinishIndex("IX_MsgHatchInbox_Finished"),
            ]);
        _json = json;
    }

    /// <summary>Gives the tenant store of one key. It reads and writes only the messages of its tenant.</summary>
    /// <param name="key">The tenant key.</param>
    /// <returns>The tenant store.</returns>
    public IInboxStore For(TenantKey key) => new TenantStore(this, key);

    /// <inheritdoc />
    public async ValueTask<FailureOr<ClaimResult<ReceivedMessage>>> ClaimDueAsync(
        int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : await _storage.RunAsync(
                () => ClaimAsync(_storage.Documents, _filter.Empty, maxCount, nowUtc, lease, projection: null, Read, ct),
                ct);

    /// <inheritdoc />
    /// <remarks>It sends the command <c>ping</c>, and reads the collection with a filter that matches no document (D441).</remarks>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => _storage.CheckHealthAsync(ct);

    /// <inheritdoc />
    public ValueTask<Failure?> CompleteAsync(ReceivedMessage message, DateTime triedAtUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        return UpdateAsync(
            message,
            Builders<BsonDocument>.Update
                .Set(Status, nameof(DeliveryStatus.Done))
                .Inc(TryCount, 1)
                .Set(LastTryAtUtc, BsonDocuments.Time(triedAtUtc))
                .Set(LeaseUntilUtc, BsonNull.Value)
                .Set(FinishedAtUtc, BsonDocuments.Time(triedAtUtc)),
            ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> FailAsync(
        ReceivedMessage message, string error, DateTime triedAtUtc, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        var status = nextTryAtUtc is null ? DeliveryStatus.Failed : DeliveryStatus.Pending;
        var update = Builders<BsonDocument>.Update
            .Set(Status, status.ToString())
            .Inc(TryCount, 1)
            .Set(LastTryAtUtc, BsonDocuments.Time(triedAtUtc))
            .Set(LeaseUntilUtc, BsonNull.Value)
            .Set(LastError, error)
            .Set(FinishedAtUtc, FinishTimeOf(status, triedAtUtc));
        return UpdateAsync(message, nextTryAtUtc is { } next ? update.Set(NextTryAtUtc, BsonDocuments.Time(next)) : update, ct);
    }

    /// <inheritdoc />
    public async ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return messages.Count == 0
            ? 0
            : await _storage.RunAsync<int>(
                async () => await MessageOperations.ReleaseAsync(
                    _storage.Documents,
                    messages.Select(static message => (
                        _filter.And(OfTenant(message.Tenant), _filter.Eq(MessageId, IdText(message.Delivery.Id))), message.Delivery.LeaseUntilUtc)),
                    nowUtc, ct),
                ct);
    }

    /// <inheritdoc />
    public async ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) =>
        maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : await _storage.RunAsync<int>(async () => await MessageOperations.PurgeAsync(_storage.Documents, finishedBeforeUtc, maxCount, ct), ct);

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct) =>
        _storage.RunAsync<int>(async () => await MessageOperations.DeleteTestDataAsync(_storage.Documents, ct), ct);

    private FailureOr<ReceivedMessage> Read(BsonDocument document) => _json.DeserializeReceived(BsonDocuments.ToJson(document, Id));

    private ValueTask<Failure?> UpdateAsync(ReceivedMessage message, UpdateDefinition<BsonDocument> update, CancellationToken ct) =>
        _storage.RunAsync(
            async () =>
            {
                var stored = _filter.And(OfTenant(message.Tenant), _filter.Eq(MessageId, IdText(message.Delivery.Id)));
                var result = await _storage.Documents.UpdateOneAsync(
                    _filter.And(stored, LeaseEndsAt(message.Delivery.LeaseUntilUtc)), update, cancellationToken: ct);
                if (result.MatchedCount > 0)
                {
                    return (Failure?)null;
                }

                return await _storage.Documents.Find(stored).AnyAsync(ct)
                    ? new Failure(FailureTypes.Conflict, $"The lease of the claim of the received message {message.Delivery.Id} ended, and another claim has the message now.")
                    : new Failure(FailureTypes.NotFound, $"The inbox has no received message with the id {message.Delivery.Id}.");
            },
            ct);

    private async ValueTask<Failure?> AddAsync(TenantKey key, ReceivedMessage message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Tenant != key.Tenant)
        {
            return new Failure(FailureTypes.ValidationFailed, $"The tenant of the received message {message.Delivery.Id} must be the tenant of the store key. Add the message through the store of its tenant.");
        }

        var json = _json.Serialize(message);
        if (json.IsFailure)
        {
            return json.Failure;
        }

        var document = MongoDbStorage.Read(() => FailureOr<BsonDocument>.ForValue(WithFlags(WithTimesAndId(BsonDocuments.FromJson(json.Value), message.Delivery), message.Flags)));
        if (document.IsFailure)
        {
            return document.Failure;
        }

        return await _storage.RunAsync(
            async () =>
            {
                await MongoDbStorage.InsertNewAsync(_storage.Documents, [document.Value], ct);
                return (Failure?)null;
            },
            ct);
    }

    private ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> QueryAsync(TenantKey key, InboxQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var filter = Filter(key, query.Ids, query.Status, query.CreatedFromUtc, query.CreatedToUtc, query.DueBeforeUtc, query.IncludeTest, query.After);
        if (query.Type is { } type)
        {
            filter &= _filter.Eq(MessageTypeField, type.Name);
        }

        return _storage.RunAsync<MessagePage<ReceivedMessageSummary>>(
            async () => await PageAsync(_storage.Documents, filter, query.Limit, _content, SummaryOf, static summary => summary.Delivery, ct),
            ct);
    }

    private ValueTask<FailureOr<ReceivedMessage?>> GetAsync(TenantKey key, Guid id, CancellationToken ct) =>
        _storage.RunAsync<ReceivedMessage?>(
            async () =>
                await _storage.Documents.Find(_filter.And(OfTenant(key.Tenant), _filter.Eq(MessageId, IdText(id)))).FirstOrDefaultAsync(ct) is { } document
                    ? Read(document).ThenIfSuccess(static message => FailureOr<ReceivedMessage?>.ForValue(message))
                    : FailureOr<ReceivedMessage?>.ForValue(null),
            ct);

    private ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TenantKey key, TrafficQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var filter = Traffic(OfTenant(key.Tenant), query);
        return _storage.RunAsync<IReadOnlyList<MessageCount>>(
            async () =>
            {
                var groups = await _storage.Documents.Aggregate()
                    .Match(filter)
                    .Group(CountGroup(new BsonDocument { { "type", "$type" }, { "status", "$delivery.status" }, { "test", IsTestExpression } }))
                    .ToListAsync(ct);
                IReadOnlyList<MessageCount> counts = [.. groups.Select(static group => new MessageCount
                {
                    Type = new MessageType(group["_id"]["type"].AsString),
                    Channel = null,
                    Status = Enum.Parse<DeliveryStatus>(group["_id"]["status"].AsString),
                    Test = group["_id"]["test"].AsBoolean,
                    Count = group["count"].AsInt32,
                    OldestDueAtUtc = OldestOf(group),
                })];
                return FailureOr<IReadOnlyList<MessageCount>>.ForValue(counts);
            },
            ct);
    }

    /// <summary>
    /// Cancels the pending documents of the ids with no active lease. A cancelled received message gets no try, so one pipeline
    /// update gives each document its last try time, or else its creation time, as the finish time (D520).
    /// </summary>
    private ValueTask<FailureOr<int>> CancelAsync(TenantKey key, IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct)
    {
        var cancel = new BsonDocument("$set", new BsonDocument
        {
            { Status, Literal(nameof(DeliveryStatus.Cancelled)) },
            { LeaseUntilUtc, BsonNull.Value },
            { FinishedAtUtc, LastTryOrCreationTime },
        });
        return _storage.RunAsync<int>(
            async () => (int)(await _storage.Documents.UpdateManyAsync(
                _filter.And(OfIds(key, ids), _filter.Eq(Status, Pending), NoActiveLease(nowUtc)), Pipeline(cancel), cancellationToken: ct)).MatchedCount,
            ct);
    }

    private static ReceivedMessageSummary SummaryOf(BsonDocument document) =>
        new()
        {
            Delivery = DeliveryOf(document),
            Tenant = TenantOf(document[Tenant]),
            Type = new MessageType(document[MessageTypeField].AsString),
            ContentVersion = document["contentVersion"].AsInt32,
            Flags = (MessageFlags)document[Flags].ToInt64(),
        };

    private sealed class TenantStore(MongoDbInboxStore store, TenantKey key) : IInboxStore
    {
        public ValueTask<Failure?> AddAsync(ReceivedMessage message, CancellationToken ct) => store.AddAsync(key, message, ct);

        public ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> QueryAsync(InboxQuery query, CancellationToken ct) =>
            store.QueryAsync(key, query, ct);

        public ValueTask<FailureOr<ReceivedMessage?>> GetAsync(Guid id, CancellationToken ct) => store.GetAsync(key, id, ct);

        public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) =>
            store.CountAsync(key, query, ct);

        public ValueTask<FailureOr<int>> RetryAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, int addedTries, CancellationToken ct) =>
            store._storage.RunAsync<int>(async () => await MessageOperations.RetryAsync(store._storage.Documents, key, ids, nowUtc, addedTries, ct), ct);

        public ValueTask<FailureOr<int>> CancelAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct) =>
            store.CancelAsync(key, ids, nowUtc, ct);
    }
}
