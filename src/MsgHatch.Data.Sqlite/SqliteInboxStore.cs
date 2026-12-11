using System.Text;
using Microsoft.Data.Sqlite;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Data.Sqlite;

/// <summary>
/// The inbox in SQLite (section 4.5, D55): one row of the table <c>MsgHatchInbox</c> for each received message, with
/// the columns of its delivery state, and its event as JSON in the column <c>Content</c> (D143). The key of a row is
/// the tenant and the id. Each operation opens its own pooled connection. It is the dispatch store of all tenants, and
/// <see cref="For"/> gives the tenant store of one key.
/// </summary>
public sealed class SqliteInboxStore : IInboxDispatchStore, IInboxHousekeepingStore, IStoreHealthCheck
{
    private const string _insert = $$"""
        INSERT OR IGNORE INTO MsgHatchInbox (
            TenantId, {{SqliteValues.DeliveryColumns}}, SchemaVersion, ContentType, ContentVersion, Flags, TraceParent, Content)
        VALUES (
            @tenantId, {{SqliteValues.DeliveryParameters}}, @schemaVersion, @contentType, @contentVersion, @flags, @traceParent,
            json_extract(@document, '$.event'))
        """;

    private const string _complete = """
        UPDATE MsgHatchInbox SET Status = 'Done', TryCount = TryCount + 1, LastTryAtUtc = @triedAtUtc, LeaseUntilUtc = NULL
        WHERE TenantId = @tenantId AND Id = @id AND LeaseUntilUtc IS @leaseUntilUtc
        """;

    private const string _fail = """
        UPDATE MsgHatchInbox SET
            Status = @status, TryCount = TryCount + 1, LastTryAtUtc = @triedAtUtc,
            NextTryAtUtc = COALESCE(@nextTryAtUtc, NextTryAtUtc), LeaseUntilUtc = NULL, LastError = @lastError
        WHERE TenantId = @tenantId AND Id = @id AND LeaseUntilUtc IS @leaseUntilUtc
        """;

    private const string _release = """
        UPDATE MsgHatchInbox SET NextTryAtUtc = @nowUtc, LeaseUntilUtc = NULL, ClaimCount = ClaimCount - 1
        WHERE TenantId = @tenantId AND LeaseUntilUtc = @leaseUntilUtc AND Id IN (SELECT value FROM json_each(@ids))
        """;

    private const int _firstSummaryColumn = SqliteValues.DeliveryColumnCount;

    private const string _isStored = "SELECT COUNT(*) FROM MsgHatchInbox WHERE TenantId = @tenantId AND Id = @id";

    private const string _deleteTestData = "DELETE FROM MsgHatchInbox WHERE (Flags & 1) <> 0";

    private const string _checkHealth = "SELECT 1 FROM MsgHatchInbox LIMIT 0";

    private const string _document = $$"""
        json_object(
            'schemaVersion', SchemaVersion, 'delivery', {{SqliteValues.DeliveryDocument}}, 'tenant', NULLIF(TenantId, ''),
            'type', ContentType, 'contentVersion', ContentVersion, 'flags', Flags, 'traceParent', TraceParent,
            'event', IIF(json_valid(Content), json(Content), Content))
        """;

    private const string _get = $"SELECT {_document} FROM MsgHatchInbox WHERE TenantId = @tenantId AND Id = @id";

    private static readonly string _query = SqliteManagement.Inbox.QueryOf("TenantId, ContentType, ContentVersion, Flags", extraFilters: string.Empty);

    private static readonly ClaimStatements _claim = new(
        NextDue: "SELECT MIN(NextTryAtUtc) FROM MsgHatchInbox WHERE Status = 'Pending'",
        Due: """
            SELECT Sequence FROM MsgHatchInbox WHERE Status = 'Pending' AND NextTryAtUtc <= @nowUtc
            ORDER BY NextTryAtUtc, Sequence LIMIT @maxCount
            """,
        Lease: $$"""
            UPDATE MsgHatchInbox SET NextTryAtUtc = @leaseUntilUtc, LeaseUntilUtc = @leaseUntilUtc, ClaimCount = ClaimCount + 1
            WHERE Sequence IN (SELECT value FROM json_each(@sequences))
            RETURNING Sequence, {{_document}}
            """,
        Fail: "UPDATE MsgHatchInbox SET Status = 'Failed', LeaseUntilUtc = NULL, LastError = @lastError WHERE Sequence = @sequence");

    private readonly MsgHatchJson _json;

    /// <summary>Makes the store on a database.</summary>
    /// <param name="connectionString">The connection string of the database, for example <c>Data Source=msghatch.db</c>.</param>
    /// <param name="json">The serializer of the messages.</param>
    /// <exception cref="ArgumentException">The connection string is not a valid SQLite connection string.</exception>
    public SqliteInboxStore(string connectionString, MsgHatchJson json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(json);
        _ = new SqliteConnectionStringBuilder(connectionString);
        ConnectionString = connectionString;
        _json = json;
    }

    /// <summary>The connection string of the database.</summary>
    public string ConnectionString { get; }

    /// <summary>Gives the tenant store of one key. It reads and writes only the messages of its tenant.</summary>
    /// <param name="key">The tenant key.</param>
    /// <returns>The tenant store.</returns>
    public IInboxStore For(TenantKey key) => new TenantStore(this, key);

    /// <inheritdoc />
    public ValueTask<FailureOr<ClaimResult<ReceivedMessage>>> ClaimDueAsync(
        int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        ValueTask.FromResult(maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : SqliteFailures.Run(() =>
            {
                using var connection = SqliteSchema.Core.Open(ConnectionString);
                return FailureOr<ClaimResult<ReceivedMessage>>.ForValue(SqliteClaim.Run(
                    connection, _claim, channel: null, maxCount, nowUtc, nowUtc + lease, document => _json.DeserializeReceived(document)));
            }, ct));

    /// <inheritdoc />
    public ValueTask<Failure?> CompleteAsync(ReceivedMessage message, DateTime triedAtUtc, CancellationToken ct) =>
        ValueTask.FromResult(Update(message, _complete, command => command.With("@triedAtUtc", SqliteValues.Time(triedAtUtc)), ct));

    /// <inheritdoc />
    public ValueTask<Failure?> FailAsync(
        ReceivedMessage message, string error, DateTime triedAtUtc, DateTime? nextTryAtUtc, CancellationToken ct) =>
        ValueTask.FromResult(Update(message, _fail, command => command
            .With("@status", (nextTryAtUtc is null ? DeliveryStatus.Failed : DeliveryStatus.Pending).ToString())
            .With("@triedAtUtc", SqliteValues.Time(triedAtUtc))
            .With("@nextTryAtUtc", SqliteValues.Time(nextTryAtUtc))
            .With("@lastError", error), ct));

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return ValueTask.FromResult(messages.Count == 0 ? 0 : SqliteFailures.Run(() => FailureOr<int>.ForValue(Release(messages, nowUtc)), ct));
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) =>
        ValueTask.FromResult(maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : SqliteFailures.Run(() => FailureOr<int>.ForValue(SqliteManagement.Inbox.Purge(ConnectionString, finishedBeforeUtc, maxCount)), ct));

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct) =>
        ValueTask.FromResult(SqliteFailures.Run(() =>
        {
            using var connection = SqliteSchema.Core.Open(ConnectionString);
            using var command = connection.Command(_deleteTestData);
            return FailureOr<int>.ForValue(command.ExecuteNonQuery());
        }, ct));

    /// <inheritdoc />
    /// <remarks>It opens a connection, and reads the table <c>MsgHatchInbox</c> with a query that gives no row (D441).</remarks>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) =>
        ValueTask.FromResult(SqliteFailures.Run(() =>
        {
            using var connection = SqliteSchema.Core.Open(ConnectionString);
            using var command = connection.Command(_checkHealth);
            _ = command.ExecuteScalar();
            return (Failure?)null;
        }, ct));

    /// <summary>Runs one update for each claim of a tenant: the messages with the same lease end and tenant (D462).</summary>
    private int Release(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc)
    {
        using var connection = SqliteSchema.Core.Open(ConnectionString);
        var released = 0;
        foreach (var claim in messages
            .Where(static message => message.Delivery.LeaseUntilUtc is not null)
            .GroupBy(static message => (message.Delivery.LeaseUntilUtc, message.Tenant)))
        {
            using var command = connection.Command(_release)
                .With("@tenantId", SqliteValues.Tenant(claim.Key.Tenant))
                .With("@leaseUntilUtc", SqliteValues.Time(claim.Key.LeaseUntilUtc))
                .With("@ids", SqliteValues.Ids([.. claim.Select(static message => message.Delivery.Id)]))
                .With("@nowUtc", SqliteValues.Time(nowUtc));
            released += command.ExecuteNonQuery();
        }

        return released;
    }

    private Failure? Update(ReceivedMessage message, string sql, Func<SqliteCommand, SqliteCommand> withValues, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        return SqliteFailures.Run(() =>
        {
            using var connection = SqliteSchema.Core.Open(ConnectionString);
            using var command = withValues(connection.Command(sql)
                .With("@tenantId", SqliteValues.Tenant(message.Tenant))
                .With("@id", SqliteValues.Id(message.Delivery.Id))
                .With("@leaseUntilUtc", SqliteValues.Time(message.Delivery.LeaseUntilUtc)));
            if (command.ExecuteNonQuery() > 0)
            {
                return null;
            }

            using var isStored = connection.Command(_isStored)
                .With("@tenantId", SqliteValues.Tenant(message.Tenant))
                .With("@id", SqliteValues.Id(message.Delivery.Id));
            return (long)isStored.ExecuteScalar()! == 0
                ? new Failure(FailureTypes.NotFound, $"The inbox has no received message with the id {message.Delivery.Id}.")
                : new Failure(FailureTypes.Conflict, $"The lease of the claim of the received message {message.Delivery.Id} ended, and another claim has the message now.");
        }, ct);
    }

    private Failure? Add(TenantKey key, ReceivedMessage message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Tenant != key.Tenant)
        {
            return new Failure(FailureTypes.ValidationFailed, $"The tenant of the received message {message.Delivery.Id} must be the tenant of the store key. Add the message through the store of its tenant.");
        }

        var document = _json.Serialize(message);
        if (document.IsFailure)
        {
            return document.Failure;
        }

        return SqliteFailures.Run(() =>
        {
            using var connection = SqliteSchema.Core.Open(ConnectionString);
            using var command = connection.Command(_insert)
                .With("@tenantId", SqliteValues.Tenant(message.Tenant))
                .WithDelivery(message.Delivery)
                .With("@schemaVersion", message.SchemaVersion)
                .With("@contentType", message.Type.Name)
                .With("@contentVersion", message.ContentVersion)
                .With("@flags", (long)message.Flags)
                .With("@traceParent", message.TraceParent)
                .With("@document", Encoding.UTF8.GetString(document.Value));
            command.ExecuteNonQuery();
            return null;
        }, ct);
    }

    private MessagePage<ReceivedMessageSummary> Query(TenantKey key, InboxQuery query)
    {
        using var connection = SqliteSchema.Core.Open(ConnectionString);
        using var command = SqliteManagement.WithFilters(
            connection.Command(_query), key, query.Ids, query.Status, query.Type, query.CreatedFromUtc, query.CreatedToUtc,
            query.DueBeforeUtc, query.IncludeTest, query.After, query.Limit);
        return SqliteManagement.Page(command, query.Limit, SummaryOf, static summary => summary.Delivery);
    }

    private FailureOr<ReceivedMessage?> Get(TenantKey key, Guid id)
    {
        using var connection = SqliteSchema.Core.Open(ConnectionString);
        using var command = connection.Command(_get).With("@tenantId", SqliteValues.Tenant(key.Tenant)).With("@id", SqliteValues.Id(id));
        return command.ExecuteScalar() is string document
            ? _json.DeserializeReceived(Encoding.UTF8.GetBytes(document)).ThenIfSuccess(static message => FailureOr<ReceivedMessage?>.ForValue(message))
            : FailureOr<ReceivedMessage?>.ForValue(null);
    }

    private static ReceivedMessageSummary SummaryOf(SqliteDataReader row) =>
        new()
        {
            Delivery = SqliteValues.DeliveryOf(row),
            Tenant = SqliteValues.ParseTenant(row.GetString(_firstSummaryColumn)),
            Type = new MessageType(row.GetString(_firstSummaryColumn + 1)),
            ContentVersion = row.GetInt32(_firstSummaryColumn + 2),
            Flags = (MessageFlags)row.GetInt64(_firstSummaryColumn + 3),
        };

    private sealed class TenantStore(SqliteInboxStore store, TenantKey key) : IInboxStore
    {
        public ValueTask<Failure?> AddAsync(ReceivedMessage message, CancellationToken ct) =>
            ValueTask.FromResult(store.Add(key, message, ct));

        public ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> QueryAsync(InboxQuery query, CancellationToken ct)
        {
            ArgumentNullException.ThrowIfNull(query);
            return ValueTask.FromResult(SqliteFailures.Run(() => FailureOr<MessagePage<ReceivedMessageSummary>>.ForValue(store.Query(key, query)), ct));
        }

        public ValueTask<FailureOr<ReceivedMessage?>> GetAsync(Guid id, CancellationToken ct) =>
            ValueTask.FromResult(SqliteFailures.Run(() => store.Get(key, id), ct));

        public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct)
        {
            ArgumentNullException.ThrowIfNull(query);
            return ValueTask.FromResult(SqliteFailures.Run(() =>
                FailureOr<IReadOnlyList<MessageCount>>.ForValue(SqliteManagement.Inbox.Count(store.ConnectionString, query, key)), ct));
        }

        public ValueTask<FailureOr<int>> RetryAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, int addedTries, CancellationToken ct)
        {
            ArgumentNullException.ThrowIfNull(ids);
            return ValueTask.FromResult(SqliteFailures.Run(() =>
                FailureOr<int>.ForValue(SqliteManagement.Inbox.Retry(store.ConnectionString, key, ids, nowUtc, addedTries)), ct));
        }

        public ValueTask<FailureOr<int>> CancelAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct)
        {
            ArgumentNullException.ThrowIfNull(ids);
            return ValueTask.FromResult(SqliteFailures.Run(() =>
                FailureOr<int>.ForValue(SqliteManagement.Inbox.Cancel(store.ConnectionString, key, ids, nowUtc)), ct));
        }
    }
}
