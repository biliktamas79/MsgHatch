using MongoDB.Bson;
using MongoDB.Driver;
using MsgHatch.Data.MongoDb;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Subscriptions.Data.MongoDb;

/// <summary>
/// The subscription store on MongoDB (section 4.5, D78, D121): one document of the collection
/// <c>MsgHatchSubscription</c> for each subscription, with its id as <c>_id</c>, its fields with camelCase names, its
/// times as <c>{ d, t }</c> (D185), and its channel settings as the sub-document <c>settings</c> converted from the JSON of
/// <see cref="ChannelSettingsJson"/> (D149, D184). The store of one tenant key reads and writes only the documents of its
/// tenant. A unique index on the tenant, the message type, the owner, the channel, and the recipient kind stops a
/// duplicate, and a missing value is null, which the index treats as one value. A second subscription with the same key,
/// or with a stored id, gives <see cref="FailureTypes.Conflict"/>. A create or an update checks the rules 2.4.2 and 2.4.3 of the
/// subscription domain in a transaction with the guard document of the owner and the message type, so the store needs a
/// replica set or a sharded cluster (C-5 of D385).
/// </summary>
public sealed class MongoDbSubscriptionStore : ISubscriptionStore
{
    /// <summary>The name of the collection.</summary>
    public const string CollectionName = "MsgHatchSubscription";

    /// <summary>
    /// The name of the collection of the guard documents: one document for each tenant, message type, and owner that a
    /// create or an update wrote, with the count of its writes (C-5 of D385).
    /// </summary>
    public const string GuardCollectionName = "MsgHatchSubscriptionGuard";

    private const string _id = "_id";
    private const string _tenant = "tenant";
    private const string _type = "type";
    private const string _level = "level";
    private const string _company = "company";
    private const string _user = "user";
    private const string _revision = "revision";
    private const string _settings = "settings";
    private const string _namedUsers = "namedUsers";
    private const string _kind = "kind";
    private const string _mandatory = "mandatory";
    private const string _channel = "channel";
    private const string _recipients = "recipients";

    private static readonly FilterDefinitionBuilder<BsonDocument> _filter = Builders<BsonDocument>.Filter;

    private static readonly SortDefinition<BsonDocument> _byId = Builders<BsonDocument>.Sort.Ascending(_id);

    private static readonly UpdateDefinition<BsonDocument> _countAWrite = Builders<BsonDocument>.Update.Inc("writes", 1);

    private static readonly Failure _standaloneServer = new(
        FailureTypes.Unavailable,
        "The MongoDB subscription store must run on a replica set or a sharded cluster, because it writes each subscription in a transaction (C-5 of D385). "
        + "The server of the connection is a standalone server. Start it as a replica set, for example a replica set with one member, and use a connection string with replicaSet.");

    private readonly MongoDbStorage _storage;
    private readonly IMongoCollection<BsonDocument> _guards;
    private readonly TransactionOptions _transactionOptions;
    private readonly BsonValue _tenantId;
    private readonly ChannelSettingsJson _settingsJson;
    private volatile bool _isTransactionServer;

    /// <summary>Makes the store of one tenant key on a database.</summary>
    /// <param name="database">The database of the stores.</param>
    /// <param name="writeTimeout">The time that the server waits for the majority to confirm a write, from 1 second to 10 minutes.</param>
    /// <param name="key">The tenant key of the store.</param>
    /// <param name="settingsJson">The JSON of the channel settings.</param>
    public MongoDbSubscriptionStore(IMongoDatabase database, TimeSpan writeTimeout, TenantKey key, ChannelSettingsJson settingsJson)
    {
        ArgumentNullException.ThrowIfNull(settingsJson);
        _storage = new MongoDbStorage(
            database,
            writeTimeout,
            CollectionName,
            [
                new CreateIndexModel<BsonDocument>(
                    new BsonDocument
                    {
                        { _tenant, 1 }, { _type, 1 }, { _level, 1 }, { _company, 1 }, { _user, 1 }, { "channel", 1 }, { "recipients", 1 },
                    },
                    new CreateIndexOptions { Name = "UX_MsgHatchSubscription_Owner", Unique = true }),
            ]);
        _guards = MongoDbStorage.CollectionOf(database, writeTimeout, GuardCollectionName);
        _transactionOptions = new TransactionOptions(writeConcern: MongoDbStorage.WriteConcernOf(writeTimeout));
        _tenantId = BsonDocuments.Text(key.Tenant?.Value);
        _settingsJson = settingsJson;
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(companies);
        ArgumentNullException.ThrowIfNull(users);
        return ReadAllAsync(
            _filter.Eq(_type, type.Name) & _filter.Or(
                _filter.Eq(_level, nameof(SubscriptionLevel.Default)),
                _filter.Eq(_level, nameof(SubscriptionLevel.Company)) & _filter.In(_company, companies.Select(static company => company.Value)),
                _filter.Eq(_level, nameof(SubscriptionLevel.User)) & _filter.In(_user, users.Select(static user => user.Value))),
            ct);
    }

    /// <inheritdoc />
    public async ValueTask<FailureOr<SubscriptionPage>> QueryAsync(SubscriptionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var filter = query.After is { } after ? FilterOf(query) & _filter.Gt(_id, after.ToString("D")) : FilterOf(query);
        var page = await ReadAllAsync(filter, ct, _byId, query.Limit);
        return page.ThenIfSuccess(subscriptions => FailureOr<SubscriptionPage>.ForValue(SubscriptionPage.Of(subscriptions, query)));
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<SubscriptionCount>>> CountAsync(SubscriptionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return _storage.RunAsync<IReadOnlyList<SubscriptionCount>>(
            async () =>
            {
                var groups = await _storage.Documents.Aggregate()
                    .Match(OfTenant(FilterOf(query)))
                    .Group(new BsonDocument
                    {
                        { _id, new BsonDocument { { _type, "$" + _type }, { _level, "$" + _level } } },
                        { "count", new BsonDocument("$sum", 1) },
                    })
                    .ToListAsync(ct);
                return FailureOr<IReadOnlyList<SubscriptionCount>>.ForValue([
                    .. groups.Select(static group => new SubscriptionCount(
                        new MessageType(group[_id][_type].AsString), Enum.Parse<SubscriptionLevel>(group[_id][_level].AsString), group["count"].AsInt32)),
                ]);
            },
            ct);
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<Subscription?>> GetAsync(Guid id, CancellationToken ct) =>
        _storage.RunAsync<Subscription?>(
            async () =>
                await _storage.Documents.Find(OfTenant(_filter.Eq(_id, id.ToString("D")))).FirstOrDefaultAsync(ct) is { } document
                    ? Read(document).ThenIfSuccess(static subscription => FailureOr<Subscription?>.ForValue(subscription))
                    : FailureOr<Subscription?>.ForValue(null),
            ct);

    /// <inheritdoc />
    public ValueTask<Failure?> AddAsync(Subscription subscription, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        var document = DocumentOf(subscription);
        return document.IsFailure
            ? ValueTask.FromResult<Failure?>(document.Failure)
            : _storage.RunAsync(
                () => WriteInATransactionAsync(
                    document.Value,
                    async (session, token) =>
                    {
                        try
                        {
                            await _storage.Documents.InsertOneAsync(session, document.Value, cancellationToken: token);
                            return null;
                        }
                        catch (MongoException exception) when (MongoDbStorage.IsDuplicateKey(exception))
                        {
                            return SameIdOrOwnerTypeChannelAndRecipients(document.Value);
                        }
                    },
                    ct),
                ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> UpdateAsync(Subscription subscription, int expectedRevision, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        var document = DocumentOf(subscription);
        return document.IsFailure ? ValueTask.FromResult<Failure?>(document.Failure) : ReplaceAsync(document.Value, expectedRevision, ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> DeleteAsync(Guid id, CancellationToken ct) =>
        _storage.RunAsync(
            async () =>
            {
                await _storage.Documents.DeleteOneAsync(OfTenant(_filter.Eq(_id, id.ToString("D"))), ct);
                return (Failure?)null;
            },
            ct);

    /// <summary>
    /// Replaces the document of the tenant with the id and the expected revision. No matched document gives
    /// <see cref="FailureTypes.Conflict"/> for a stored id, and <see cref="FailureTypes.NotFound"/> else. A change into the key of
    /// another document gives <see cref="FailureTypes.Conflict"/>.
    /// </summary>
    private ValueTask<Failure?> ReplaceAsync(BsonDocument document, int expectedRevision, CancellationToken ct) =>
        _storage.RunAsync(
            () => WriteInATransactionAsync(
                document,
                async (session, token) =>
                {
                    var id = _filter.Eq(_id, document[_id]);
                    try
                    {
                        var replaced = await _storage.Documents.ReplaceOneAsync(
                            session, OfTenant(id & _filter.Eq(_revision, expectedRevision)), document, cancellationToken: token);
                        return replaced.MatchedCount > 0 ? null
                            : await _storage.Documents.CountDocumentsAsync(session, OfTenant(id), cancellationToken: token) > 0
                                ? new Failure(FailureTypes.Conflict, $"The stored revision of subscription {document[_id].AsString} is not the expected {expectedRevision}. Read the subscription again.")
                                : new Failure(FailureTypes.NotFound, $"The store has no subscription with the id {document[_id].AsString}.");
                    }
                    catch (MongoException exception) when (MongoDbStorage.IsDuplicateKey(exception))
                    {
                        return SameIdOrOwnerTypeChannelAndRecipients(document);
                    }
                },
                ct),
            ct);

    /// <summary>
    /// Runs a write with its check of the rules 2.4.2 and 2.4.3 in one transaction (C-5 of D385). The transaction first
    /// counts the write in the guard document of the tenant, the message type, and the owner. So of two parallel writes of
    /// one owner and message type, MongoDB ends one with a write conflict, and the driver runs it again, where it reads the
    /// other write. The unique index checks the rule 2.4.1. A write that gives an error ends its transaction with no change.
    /// A write in a transaction ignores the write concern of its collection, so the transaction gets the majority with the
    /// write timeout in its own options (D536). The driver tries a commit with an unknown result again for up to 120 seconds,
    /// and each try waits at most the write timeout.
    /// </summary>
    private async ValueTask<Failure?> WriteInATransactionAsync(
        BsonDocument document, Func<IClientSessionHandle, CancellationToken, Task<Failure?>> write, CancellationToken ct)
    {
        if (await StandaloneServerErrorAsync(ct) is { } standalone)
        {
            return standalone;
        }

        using var session = await _storage.Database.Client.StartSessionAsync(cancellationToken: ct);
        return await session.WithTransactionAsync(
            async (transaction, token) =>
            {
                await _guards.UpdateOneAsync(
                    transaction, _filter.Eq(_id, GuardIdOf(document)), _countAWrite, new UpdateOptions { IsUpsert = true }, token);
                var error = await BreaksARuleAsync(transaction, document, token) ? ConflictWithTheOwner(document) : await write(transaction, token);
                if (error is not null)
                {
                    await transaction.AbortTransactionAsync(token);
                }

                return error;
            },
            _transactionOptions,
            ct);
    }

    /// <summary>
    /// Gives an error when the server of the connection is a standalone server, which has no transactions. The reply of
    /// <c>hello</c> has <c>setName</c> on a replica set, <c>msg: "isdbgrid"</c> on a router of a sharded cluster, and
    /// <c>serviceId</c> behind a load balancer. The store asks one time after a reply with transactions, and again after a
    /// reply with none, so a server that becomes a replica set needs no restart of the host.
    /// </summary>
    private async ValueTask<Failure?> StandaloneServerErrorAsync(CancellationToken ct)
    {
        if (_isTransactionServer)
        {
            return null;
        }

        var hello = await _storage.Database.RunCommandAsync<BsonDocument>(new BsonDocument("hello", 1), cancellationToken: ct);
        _isTransactionServer = hello.Contains("setName")
            || (hello.TryGetValue("msg", out var message) && message.IsString && message.AsString == "isdbgrid")
            || hello.Contains("serviceId");
        return _isTransactionServer ? null : _standaloneServer;
    }

    /// <summary>
    /// Whether another document of the owner and the message type breaks the rule 2.4.2 or 2.4.3 with the document: an
    /// opt-out for all channels next to a subscription for the scope users, in either order.
    /// </summary>
    private async Task<bool> BreaksARuleAsync(IClientSessionHandle session, BsonDocument document, CancellationToken ct)
    {
        var rules = new List<FilterDefinition<BsonDocument>>(2);
        if (IsOptOutForAllChannels(document))
        {
            rules.Add(_filter.Eq(_recipients, nameof(RecipientKind.ScopeUsers)));
        }

        if (document[_recipients].AsString == nameof(RecipientKind.ScopeUsers))
        {
            rules.Add(_filter.Eq(_kind, nameof(SubscriptionKind.OptOut)) & _filter.Eq(_channel, BsonNull.Value));
        }

        if (rules.Count == 0)
        {
            return false;
        }

        var otherOfTheOwner = _filter.Eq(_type, document[_type]) & _filter.Eq(_level, document[_level]) & _filter.Eq(_company, document[_company])
            & _filter.Eq(_user, document[_user]) & _filter.Ne(_id, document[_id]);
        return await _storage.Documents.CountDocumentsAsync(
            session, OfTenant(otherOfTheOwner & _filter.Or(rules)), new CountOptions { Limit = 1 }, ct) > 0;
    }

    private static bool IsOptOutForAllChannels(BsonDocument document) =>
        document[_kind].AsString == nameof(SubscriptionKind.OptOut) && document[_channel].IsBsonNull;

    private static BsonDocument GuardIdOf(BsonDocument document) => new()
    {
        { _tenant, document[_tenant] }, { _type, document[_type] }, { _level, document[_level] }, { _company, document[_company] }, { _user, document[_user] },
    };

    private static FilterDefinition<BsonDocument> FilterOf(SubscriptionQuery query)
    {
        var filter = _filter.Empty;
        filter = query.Type is { } type ? filter & _filter.Eq(_type, type.Name) : filter;
        filter = query.Company is { } company ? filter & _filter.Eq(_company, company.Value) : filter;
        filter = query.User is { } user ? filter & _filter.Eq(_user, user.Value) : filter;
        filter = query.Level is { } level ? filter & _filter.Eq(_level, level.ToString()) : filter;
        filter = query.Kind is { } kind ? filter & _filter.Eq(_kind, kind.ToString()) : filter;
        filter = query.Channel is { } channel ? filter & _filter.Eq(_channel, channel.Name) : filter;
        return query.Mandatory is { } mandatory ? filter & _filter.Eq(_mandatory, mandatory) : filter;
    }

    private FilterDefinition<BsonDocument> OfTenant(FilterDefinition<BsonDocument> filter) => _filter.Eq(_tenant, _tenantId) & filter;

    private ValueTask<FailureOr<IReadOnlyList<Subscription>>> ReadAllAsync(
        FilterDefinition<BsonDocument> filter, CancellationToken ct, SortDefinition<BsonDocument>? sort = null, int? limit = null) =>
        _storage.RunAsync<IReadOnlyList<Subscription>>(
            async () =>
            {
                var documents = await _storage.Documents.Find(OfTenant(filter)).Sort(sort).Limit(limit).ToListAsync(ct);
                var subscriptions = new List<Subscription>(documents.Count);
                foreach (var document in documents)
                {
                    var subscription = Read(document);
                    if (subscription.IsFailure)
                    {
                        return subscription.Failure!;
                    }

                    subscriptions.Add(subscription.Value);
                }

                return subscriptions;
            },
            ct);

    private FailureOr<BsonDocument> DocumentOf(Subscription subscription)
    {
        SerializedSettings? settings = null;
        if (subscription.Settings is { } value)
        {
            var serialized = _settingsJson.Serialize(subscription.Channel.GetValueOrDefault(), value);
            if (serialized.IsFailure)
            {
                return serialized.Failure!;
            }

            settings = serialized.Value;
        }

        return MongoDbStorage.Read(() => FailureOr<BsonDocument>.ForValue(new BsonDocument
        {
            { _id, subscription.Id.ToString("D") },
            { _revision, subscription.Revision },
            { _tenant, _tenantId },
            { _level, subscription.Owner.Level.ToString() },
            { _company, BsonDocuments.Text(subscription.Owner.Company?.Value) },
            { _user, BsonDocuments.Text(subscription.Owner.User?.Value) },
            { _type, subscription.Type.Name },
            { "kind", subscription.Kind.ToString() },
            { "channel", BsonDocuments.Text(subscription.Channel?.Name) },
            { "settingsType", BsonDocuments.Text(settings?.ContentType) },
            { "settingsVersion", settings is null ? BsonNull.Value : new BsonInt32(settings.Version) },
            { _settings, settings is null ? BsonNull.Value : BsonDocuments.ValueOfJson(settings.Json) },
            { "recipients", subscription.Recipients.Kind.ToString() },
            {
                _namedUsers, subscription.Recipients.Kind == RecipientKind.NamedUsers
                    ? new BsonArray(subscription.Recipients.Users.Select(static user => user.Value))
                    : BsonNull.Value
            },
            { _mandatory, subscription.Mandatory },
            { "createdAtUtc", BsonDocuments.Time(subscription.CreatedAtUtc) },
            { "lastModifiedAtUtc", BsonDocuments.Time(subscription.LastModifiedAtUtc) },
        }));
    }

    /// <summary>Reads a stored document. Each caller runs it inside the boundary of the storage, which turns an invalid value into an error.</summary>
    /// <exception cref="InvalidCastException">A field has another BSON type.</exception>
    /// <exception cref="ArgumentException">A field has an invalid name, id, or enum value.</exception>
    private FailureOr<Subscription> Read(BsonDocument document)
    {
        ChannelSettings? settings = null;
        if (!document[_settings].IsBsonNull)
        {
            var read = _settingsJson.Deserialize(
                document["settingsType"].AsString, document["settingsVersion"].AsInt32, BsonDocuments.ToJsonText(document[_settings]));
            if (read.IsFailure)
            {
                return read.Failure!;
            }

            settings = read.Value;
        }

        return new Subscription(
            Guid.Parse(document[_id].AsString),
            document[_revision].AsInt32,
            OwnerOf(Enum.Parse<SubscriptionLevel>(document[_level].AsString), BsonDocuments.NullableTextOf(document[_company]),
                BsonDocuments.NullableTextOf(document[_user])),
            new MessageType(document[_type].AsString),
            Enum.Parse<SubscriptionKind>(document["kind"].AsString),
            BsonDocuments.NullableTextOf(document["channel"]) is { } channel ? new ChannelId(channel) : null,
            settings,
            RecipientsOf(Enum.Parse<RecipientKind>(document["recipients"].AsString), document[_namedUsers]),
            document["mandatory"].AsBoolean,
            BsonDocuments.TimeOf(document["createdAtUtc"]),
            BsonDocuments.TimeOf(document["lastModifiedAtUtc"]));
    }

    /// <exception cref="ArgumentException">The owner ids do not match the level.</exception>
    private static SubscriptionOwner OwnerOf(SubscriptionLevel level, string? company, string? user) => (level, company, user) switch
    {
        (SubscriptionLevel.Default, null, null) => SubscriptionOwner.Default,
        (SubscriptionLevel.Company, { } id, null) => SubscriptionOwner.ForCompany(new CompanyId(id)),
        (SubscriptionLevel.User, null, { } id) => SubscriptionOwner.ForUser(new UserId(id)),
        _ => throw new ArgumentException(
            $"A subscription owner must have the level Default, Company, or User, and only the id of its level: no id for Default, a company id for Company, and a user id for User. The document has the level {level}, {(company is null ? "no" : "a")} company id, and {(user is null ? "no" : "a")} user id."),
    };

    /// <exception cref="InvalidCastException">The named users are not an array of texts.</exception>
    private static SubscriptionRecipients RecipientsOf(RecipientKind kind, BsonValue namedUsers) => kind switch
    {
        RecipientKind.NamedUsers => SubscriptionRecipients.ForUsers([.. namedUsers.AsBsonArray.Select(static user => new UserId(user.AsString))]),
        RecipientKind.Company => SubscriptionRecipients.Company,
        RecipientKind.Addresses => SubscriptionRecipients.Addresses,
        _ => SubscriptionRecipients.ScopeUsers,
    };

    private static Failure ConflictWithTheOwner(BsonDocument document) =>
        new(FailureTypes.Conflict, $"The change of subscription {document[_id].AsString} conflicts with a stored subscription of the owner for the message type {document[_type].AsString} (rules 2.4.2 and 2.4.3).");

    private static Failure SameIdOrOwnerTypeChannelAndRecipients(BsonDocument document) =>
        new(
            FailureTypes.Conflict,
            $"The store already has a subscription with the id {document[_id].AsString}, or the owner already has a subscription for the message type {document[_type].AsString} with the same channel and the recipients {document[_recipients].AsString} (rule 2.4.1).");
}
