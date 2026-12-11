using System.Text;
using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;
using static MsgHatch.Data.MongoDb.MessageOperations;

namespace MsgHatch.Data.MongoDb;

/// <summary>
/// The outbox on MongoDB (section 4.5, D121): one document of the collection <c>MsgHatchOutbox</c> for each outgoing
/// message, converted from the JSON document of <see cref="MsgHatchJson"/> (D184), with each time as <c>{ d, t }</c>
/// (D185), and its publish tries in the embedded array <c>tries</c> (D27). The collection <c>MsgHatchChannelState</c> has
/// one document for each insert-only state row of a channel, with the unique index on the channel and the version (D106,
/// D277). It is the dispatch store of all tenants, and <see cref="For"/> gives the tenant store of one key.
/// </summary>
public sealed class MongoDbOutboxStore
    : IOutboxDispatchStore, IOutboxHousekeepingStore, IChannelStateStore, IStoreHealthCheck
{
    /// <summary>The name of the collection of the outgoing messages.</summary>
    public const string CollectionName = "MsgHatchOutbox";

    /// <summary>The name of the collection of the state rows of the channels.</summary>
    public const string ChannelStateCollectionName = "MsgHatchChannelState";

    private const string _channel = "channel";
    private const string _tries = "tries";
    private const string _reason = "reason";
    private const string _nextCheckAtUtc = "nextCheckAtUtc";
    private const string _version = "version";
    private const string _kind = "kind";
    private const string _sinceUtc = "sinceUtc";
    private const string _previousKind = "previousKind";
    private const string _previousDurationMs = "previousDurationMs";
    private const string _errorCode = "errorCode";
    private const string _errorName = "errorName";
    private const string _note = "note";

    private static readonly FilterDefinitionBuilder<BsonDocument> _filter = Builders<BsonDocument>.Filter;

    private static readonly string[] _content = ["trace", "envelope", _tries];

    /// <summary>The fields that a claim reads: each field but the history of the tries, which a claim does not use (F-11 of D385).</summary>
    private static readonly ProjectionDefinition<BsonDocument, BsonDocument> _readByAClaim = new BsonDocument(_tries, 0);

    private readonly MongoDbStorage _storage;
    private readonly MongoDbStorage _states;
    private readonly MsgHatchJson _json;

    /// <summary>Makes the store on a database.</summary>
    /// <param name="database">The database of the stores.</param>
    /// <param name="writeTimeout">The time that the server waits for the majority to confirm a write, from 1 second to 10 minutes.</param>
    /// <param name="json">The serializer of the messages.</param>
    public MongoDbOutboxStore(IMongoDatabase database, TimeSpan writeTimeout, MsgHatchJson json)
    {
        ArgumentNullException.ThrowIfNull(json);
        _storage = new MongoDbStorage(
            database,
            writeTimeout,
            CollectionName,
            [
                Index("UX_MsgHatchOutbox_Id", new BsonDocument(MessageId, 1), unique: true),
                DueIndex("IX_MsgHatchOutbox_Due", _channel),
                Index("IX_MsgHatchOutbox_Created", new BsonDocument { { Tenant, 1 }, { CreatedAtTicks, 1 }, { MessageId, 1 } }),
                Index("IX_MsgHatchOutbox_Target", new BsonDocument { { Tenant, 1 }, { "target.kind", 1 }, { "target.id", 1 }, { CreatedAtTicks, 1 } }),
                Index("IX_MsgHatchOutbox_Source", new BsonDocument("sourceMessageId", 1)),
                FinishIndex("IX_MsgHatchOutbox_Finished"),
            ]);
        _states = new MongoDbStorage(
            database, writeTimeout, ChannelStateCollectionName,
            [Index("UX_MsgHatchChannelState_Version", new BsonDocument { { _channel, 1 }, { _version, 1 } }, unique: true)]);
        _json = json;
    }

    /// <summary>Gives the tenant store of one key. It reads and writes only the messages of its tenant.</summary>
    /// <param name="key">The tenant key.</param>
    /// <returns>The tenant store.</returns>
    public IOutboxStore For(TenantKey key) => new TenantStore(this, key);

    /// <inheritdoc />
    public async ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync(
        ChannelId channel, int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : await _storage.RunAsync(
                async () => (await LatestStateAsync(channel, ct))?.ToDown() is { } down
                    ? new ClaimResult<OutgoingMessage>([], NextDueAtUtc: null, down)
                    : await ClaimAsync(_storage.Documents, _filter.Eq(_channel, channel.Name), maxCount, nowUtc, lease, _readByAClaim, Read, ct),
                ct);

    /// <inheritdoc />
    public ValueTask<Failure?> RecordTryAsync(
        OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(publishTry);
        var status = publishTry.StatusAfter(nextTryAtUtc);
        var id = IdText(message.Delivery.Id);
        var update = Builders<BsonDocument>.Update
            .Push(_tries, TryDocument(publishTry))
            .Set(Status, status.ToString())
            .Set(TryCount, publishTry.TryNumber)
            .Set(LastTryAtUtc, BsonDocuments.Time(publishTry.FinishedAtUtc))
            .Set(LeaseUntilUtc, BsonNull.Value)
            .Set(LastError, BsonDocuments.Text(publishTry.ErrorText()))
            .Set(FinishedAtUtc, FinishTimeOf(status, publishTry.FinishedAtUtc));
        if (status == DeliveryStatus.Pending && nextTryAtUtc is { } next)
        {
            update = update.Set(NextTryAtUtc, BsonDocuments.Time(next));
        }

        return _storage.RunAsync(
            async () =>
            {
                var result = await _storage.Documents.UpdateOneAsync(
                    _filter.And(_filter.Eq(MessageId, id), _filter.Eq(TryCount, publishTry.TryNumber - 1)), update, cancellationToken: ct);
                return result.MatchedCount == 0 && await _storage.Documents.CountDocumentsAsync(_filter.Eq(MessageId, id), cancellationToken: ct) == 0
                    ? new Failure(FailureTypes.NotFound, $"The outbox has no outgoing message with the id {id}.")
                    : null;
            },
            ct);
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) => Count(_filter.Empty, query, ct);

    /// <inheritdoc />
    public async ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return messages.Count == 0
            ? 0
            : await _storage.RunAsync<int>(
                async () => await MessageOperations.ReleaseAsync(
                    _storage.Documents,
                    messages.Select(static message => (_filter.Eq(MessageId, IdText(message.Delivery.Id)), message.Delivery.LeaseUntilUtc)),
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

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> GetDownChannelsAsync(CancellationToken ct) =>
        _states.RunAsync<IReadOnlyList<ChannelDown>>(
            async () =>
            {
                var latest = await LatestOfEachChannelAsync(_filter.Empty, ct);
                IReadOnlyList<ChannelDown> downs = [.. latest.Select(static row => row.ToDown()).OfType<ChannelDown>()];
                return FailureOr<IReadOnlyList<ChannelDown>>.ForValue(downs);
            },
            ct);

    /// <inheritdoc />
    public ValueTask<FailureOr<bool>> SetChannelDownAsync(ChannelDown down, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(down);
        return _states.RunAsync(
            async () => await ChannelState.ChangeAsync(
                async token => await LatestStateAsync(down.Channel, token), latest => ChannelState.AfterDown(latest, down),
                (row, token) => TryAddStateAsync(row, token), ct),
            ct);
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<ChannelState>>> GetChannelStatesAsync(DateTime fromUtc, CancellationToken ct) =>
        _states.RunAsync<IReadOnlyList<ChannelState>>(
            async () =>
            {
                var since = await _states.Documents.Find(_filter.Gte($"{_sinceUtc}.{BsonDocuments.Ticks}", fromUtc.Ticks)).ToListAsync(ct);
                var currentAtFrom = await LatestOfEachChannelAsync(_filter.Lt($"{_sinceUtc}.{BsonDocuments.Ticks}", fromUtc.Ticks), ct);
                return FailureOr<IReadOnlyList<ChannelState>>.ForValue(ChannelState.NewestFirst([.. since.Select(StateOf), .. currentAtFrom], fromUtc));
            },
            ct);

    /// <inheritdoc />
    public ValueTask<FailureOr<bool>> SetChannelUpAsync(ChannelId channel, ChannelDownReason? reason, DateTime upAtUtc, CancellationToken ct) =>
        _states.RunAsync(
            async () => await ChannelState.ChangeAsync(
                async token => await LatestStateAsync(channel, token), latest => ChannelState.AfterUp(latest, channel, reason, upAtUtc),
                (row, token) => TryAddStateAsync(row, token), ct),
            ct);

    /// <inheritdoc />
    public ValueTask<FailureOr<bool>> TryStartChannelCheckAsync(
        ChannelId channel, DateTime nowUtc, DateTime nextCheckAtUtc, CancellationToken ct) =>
        _states.RunAsync<bool>(
            async () => await LatestStateAsync(channel, ct) is { } latest && (await _states.Documents.UpdateOneAsync(
                _filter.And(
                    _filter.Eq(_channel, channel.Name), _filter.Eq(_version, latest.Version), _filter.Eq(_kind, nameof(ChannelStateKind.Down)),
                    _filter.Eq(_reason, nameof(ChannelDownReason.Errors)), _filter.Lte($"{_nextCheckAtUtc}.{BsonDocuments.Ticks}", nowUtc.Ticks)),
                Builders<BsonDocument>.Update.Set(_nextCheckAtUtc, BsonDocuments.Time(nextCheckAtUtc)),
                cancellationToken: ct)).MatchedCount > 0,
            ct);

    /// <inheritdoc />
    /// <remarks>It sends the command <c>ping</c>, and reads the collection with a filter that matches no document (D441).</remarks>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => _storage.CheckHealthAsync(ct);

    private async Task<ChannelState?> LatestStateAsync(ChannelId channel, CancellationToken ct) =>
        await _states.Documents.Find(_filter.Eq(_channel, channel.Name)).Sort(Builders<BsonDocument>.Sort.Descending(_version)).FirstOrDefaultAsync(ct)
            is { } document ? StateOf(document) : null;

    /// <summary>Gives the row with the highest version of each channel among the rows of a filter.</summary>
    private async Task<List<ChannelState>> LatestOfEachChannelAsync(FilterDefinition<BsonDocument> filter, CancellationToken ct)
    {
        var documents = await _states.Documents.Aggregate()
            .Match(filter)
            .Sort(Builders<BsonDocument>.Sort.Ascending(_channel).Descending(_version))
            .Group(new BsonDocument { { Id, $"${_channel}" }, { "row", new BsonDocument("$first", "$$ROOT") } })
            .ReplaceRoot<BsonDocument>("$row")
            .ToListAsync(ct);
        return [.. documents.Select(StateOf)];
    }

    /// <summary>Inserts a state row. A stored version gives a duplicate key, so the row stays, and gives false (D277).</summary>
    private async ValueTask<bool> TryAddStateAsync(ChannelState row, CancellationToken ct)
    {
        try
        {
            await _states.Documents.InsertOneAsync(StateDocument(row), cancellationToken: ct);
            return true;
        }
        catch (MongoException exception) when (MongoDbStorage.IsDuplicateKey(exception))
        {
            return false;
        }
    }

    /// <summary>A state row as one document, with the ObjectId of its start time and the counter of the driver (D187).</summary>
    private static BsonDocument StateDocument(ChannelState row) =>
        new()
        {
            { Id, ObjectId.GenerateNewId((int)((row.SinceUtc.Ticks - DateTime.UnixEpoch.Ticks) / TimeSpan.TicksPerSecond)) },
            { _channel, row.Channel.Name },
            { _version, row.Version },
            { _kind, row.Kind.ToString() },
            { _sinceUtc, BsonDocuments.Time(row.SinceUtc) },
            { _previousKind, BsonDocuments.Text(row.PreviousKind?.ToString()) },
            { _previousDurationMs, row.PreviousDuration is { } duration ? new BsonInt64((long)duration.TotalMilliseconds) : BsonNull.Value },
            { _reason, BsonDocuments.Text(row.Reason?.ToString()) },
            { _nextCheckAtUtc, BsonDocuments.Time(row.NextCheckAtUtc) },
            { _errorCode, row.ErrorCode is { } code ? new BsonInt32(code) : BsonNull.Value },
            { _errorName, BsonDocuments.Text(row.ErrorName) },
            { _note, BsonDocuments.Text(row.Note) },
        };

    /// <exception cref="ArgumentException">The document has an invalid channel name, kind, or reason.</exception>
    /// <exception cref="InvalidCastException">A field has another BSON type.</exception>
    private static ChannelState StateOf(BsonDocument document) =>
        new()
        {
            Channel = new ChannelId(document[_channel].AsString),
            Version = document[_version].AsInt32,
            Kind = Enum.Parse<ChannelStateKind>(document[_kind].AsString),
            SinceUtc = BsonDocuments.TimeOf(document[_sinceUtc]),
            PreviousKind = BsonDocuments.NullableTextOf(document[_previousKind]) is { } previousKind ? Enum.Parse<ChannelStateKind>(previousKind) : null,
            PreviousDuration = document[_previousDurationMs].IsBsonNull ? null : TimeSpan.FromMilliseconds(document[_previousDurationMs].AsInt64),
            Reason = BsonDocuments.NullableTextOf(document[_reason]) is { } reason ? Enum.Parse<ChannelDownReason>(reason) : null,
            NextCheckAtUtc = BsonDocuments.NullableTimeOf(document[_nextCheckAtUtc]),
            ErrorCode = document[_errorCode].IsBsonNull ? null : document[_errorCode].AsInt32,
            ErrorName = BsonDocuments.NullableTextOf(document[_errorName]),
            Note = BsonDocuments.NullableTextOf(document[_note]),
        };

    /// <summary>A publish try as one document of the array <c>tries</c>, with the names of section 4.5.</summary>
    private static BsonDocument TryDocument(PublishTry publishTry) =>
        new()
        {
            { "tryNumber", publishTry.TryNumber },
            { "startedAtUtc", BsonDocuments.Time(publishTry.StartedAtUtc) },
            { "finishedAtUtc", BsonDocuments.Time(publishTry.FinishedAtUtc) },
            { "outcome", publishTry.Outcome.ToString() },
            { "providerMessageId", BsonDocuments.Text(publishTry.ProviderMessageId) },
            { "providerResponse", BsonDocuments.Text(publishTry.ProviderResponse) },
            { "errorCode", publishTry.ErrorCode is { } code ? new BsonInt32(code) : BsonNull.Value },
            { "errorName", BsonDocuments.Text(publishTry.ErrorName) },
            { "errorMessage", BsonDocuments.Text(publishTry.ErrorMessage) },
        };

    private FailureOr<OutgoingMessage> Read(BsonDocument document) => _json.DeserializeOutgoing(BsonDocuments.ToJson(document, Id, _tries));

    private async ValueTask<Failure?> AddAsync(TenantKey key, IReadOnlyList<OutgoingMessage> messages, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (messages.Any(message => message.Tenant != key.Tenant))
        {
            return new Failure(FailureTypes.ValidationFailed, "The tenant of each outgoing message must be the tenant of the store key. Add the messages through the store of their tenant.");
        }

        var documents = new List<BsonDocument>(messages.Count);
        foreach (var message in messages)
        {
            var json = _json.Serialize(message);
            if (json.IsFailure)
            {
                return json.Failure;
            }

            var document = MongoDbStorage.Read(() => FailureOr<BsonDocument>.ForValue(
                WithFlags(WithTimesAndId(BsonDocuments.FromJson(json.Value), message.Delivery), message.Flags).Add(_tries, new BsonArray())));
            if (document.IsFailure)
            {
                return document.Failure;
            }

            documents.Add(document.Value);
        }

        return documents.Count == 0
            ? null
            : await _storage.RunAsync(
                async () =>
                {
                    await MongoDbStorage.InsertNewAsync(_storage.Documents, documents, ct);
                    return (Failure?)null;
                },
                ct);
    }

    private ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> QueryAsync(TenantKey key, OutboxQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var filter = Filter(key, query.Ids, query.Status, query.CreatedFromUtc, query.CreatedToUtc, query.DueBeforeUtc, query.IncludeTest, query.After);
        if (query.Type is { } type)
        {
            filter &= _filter.Eq(MessageTypeField, type.Name);
        }

        if (query.Channel is { } channel)
        {
            filter &= _filter.Eq(_channel, channel.Name);
        }

        if (query.Target is { } target)
        {
            filter &= _filter.Eq("target.kind", target.Kind.ToString()) & _filter.Eq("target.id", target.Id);
        }

        if (query.SourceMessageId is { } source)
        {
            filter &= _filter.Eq("sourceMessageId", IdText(source));
        }

        return _storage.RunAsync<MessagePage<OutgoingMessageSummary>>(
            async () => await PageAsync(_storage.Documents, filter, query.Limit, _content, SummaryOf, static summary => summary.Delivery, ct),
            ct);
    }

    private ValueTask<FailureOr<OutgoingMessageHistory?>> GetAsync(TenantKey key, Guid id, CancellationToken ct) =>
        _storage.RunAsync<OutgoingMessageHistory?>(
            async () =>
            {
                if (await _storage.Documents.Find(_filter.And(OfTenant(key.Tenant), _filter.Eq(MessageId, IdText(id)))).FirstOrDefaultAsync(ct)
                    is not { } document)
                {
                    return FailureOr<OutgoingMessageHistory?>.ForValue(null);
                }

                var message = Read(document);
                var tries = MsgHatchJson.DeserializeTries(id, Encoding.UTF8.GetBytes(BsonDocuments.ToJsonText(document[_tries])));
                return message.Failure ?? tries.Failure ?? (FailureOr<OutgoingMessageHistory?>)new OutgoingMessageHistory(message.Value, tries.Value);
            },
            ct);

    /// <param name="scope">The documents of one tenant, or of all tenants.</param>
    /// <param name="query">The filters.</param>
    /// <param name="ct">The cancel token.</param>
    private ValueTask<FailureOr<IReadOnlyList<MessageCount>>> Count(FilterDefinition<BsonDocument> scope, TrafficQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var filter = Traffic(scope, query);
        return _storage.RunAsync<IReadOnlyList<MessageCount>>(
            async () =>
            {
                var groups = await _storage.Documents.Aggregate()
                    .Match(filter)
                    .Group(CountGroup(new BsonDocument
                    {
                        { "type", "$type" }, { _channel, "$channel" }, { "status", "$delivery.status" }, { "test", IsTestExpression },
                    }))
                    .ToListAsync(ct);
                IReadOnlyList<MessageCount> counts = [.. groups.Select(static group => new MessageCount
                {
                    Type = new MessageType(group["_id"]["type"].AsString),
                    Channel = new ChannelId(group["_id"][_channel].AsString),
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
    /// Cancels the pending documents of the ids with no active lease, and appends the cancelled try with the next try
    /// number of each document (D110). One pipeline update reads the stored try count of each document.
    /// </summary>
    private ValueTask<FailureOr<int>> CancelAsync(TenantKey key, IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct)
    {
        var filter = _filter.And(OfIds(key, ids), _filter.Eq(Status, Pending), NoActiveLease(nowUtc));
        var nextTryNumber = new BsonDocument("$add", new BsonArray { "$delivery.tryCount", 1 });
        var cancelledTry = new BsonDocument(TryDocument(PublishTry.Cancel(Guid.Empty, tryNumber: 0, nowUtc)).Select(static element =>
            new BsonElement(element.Name, Literal(element.Value))))
        {
            ["tryNumber"] = nextTryNumber,
        };
        var cancel = new BsonDocument("$set", new BsonDocument
        {
            { Status, Literal(nameof(DeliveryStatus.Cancelled)) },
            { LeaseUntilUtc, BsonNull.Value },
            { TryCount, nextTryNumber },
            { LastTryAtUtc, Literal(BsonDocuments.Time(nowUtc)) },
            { FinishedAtUtc, Literal(BsonDocuments.Time(nowUtc)) },
            { _tries, new BsonDocument("$concatArrays", new BsonArray { "$tries", new BsonArray { cancelledTry } }) },
        });
        return _storage.RunAsync<int>(
            async () => (int)(await _storage.Documents.UpdateManyAsync(filter, Pipeline(cancel), cancellationToken: ct)).MatchedCount,
            ct);
    }

    private static OutgoingMessageSummary SummaryOf(BsonDocument document) =>
        new()
        {
            Delivery = DeliveryOf(document),
            SourceMessageId = Guid.Parse(document["sourceMessageId"].AsString),
            Tenant = TenantOf(document[Tenant]),
            Type = new MessageType(document[MessageTypeField].AsString),
            Channel = new ChannelId(document[_channel].AsString),
            Target = new DeliveryTarget(Enum.Parse<DeliveryTargetKind>(document["target"]["kind"].AsString), document["target"]["id"].AsString),
            ContentType = document["contentType"].AsString,
            ContentVersion = document["contentVersion"].AsInt32,
            Flags = (MessageFlags)document[Flags].ToInt64(),
        };

    private sealed class TenantStore(MongoDbOutboxStore store, TenantKey key) : IOutboxStore
    {
        public ValueTask<Failure?> AddAsync(IReadOnlyList<OutgoingMessage> messages, CancellationToken ct) => store.AddAsync(key, messages, ct);

        public ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> QueryAsync(OutboxQuery query, CancellationToken ct) =>
            store.QueryAsync(key, query, ct);

        public ValueTask<FailureOr<OutgoingMessageHistory?>> GetAsync(Guid id, CancellationToken ct) => store.GetAsync(key, id, ct);

        public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) =>
            store.Count(OfTenant(key.Tenant), query, ct);

        public ValueTask<FailureOr<int>> RetryAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, int addedTries, CancellationToken ct) =>
            store._storage.RunAsync<int>(async () => await MessageOperations.RetryAsync(store._storage.Documents, key, ids, nowUtc, addedTries, ct), ct);

        public ValueTask<FailureOr<int>> CancelAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct) =>
            store.CancelAsync(key, ids, nowUtc, ct);
    }
}
