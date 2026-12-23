using Microsoft.EntityFrameworkCore;
using MsgHatch.Data.EFCore.Messages;
using MsgHatch.Data.EFCore.Model;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Persistence;

namespace MsgHatch.Data.EFCore;

/// <summary>
/// The inbox on EF Core (section 4.5, D120, D318): one row of the table <c>Inbox</c> for each received message,
/// with the columns of its delivery state, and its event as JSON in the column <c>Content</c> (D143). The key of a row is
/// the tenant and the id, so an add of a stored key changes nothing. Each operation makes its own context through the
/// pooled factory (D130), except the staged add of the tenant store of <see cref="For(TenantKey, DbContext)"/>, which adds
/// to the context of the host (D332). It is the dispatch store of all tenants, and <see cref="For(TenantKey)"/> gives the
/// tenant store of one key.
/// </summary>
public sealed class EntityFrameworkInboxStore : IInboxDispatchStore, IInboxHousekeepingStore, IStoreHealthCheck
{
    private readonly StoreContexts<MsgHatchDbContext> _contexts;
    private readonly MsgHatchJson _json;

    /// <summary>Makes the store on the contexts of a factory.</summary>
    /// <param name="contexts">The pooled factory of the contexts.</param>
    /// <param name="json">The serializer of the messages.</param>
    /// <param name="classifiers">
    /// The exception classifiers of the host (D141, D322). The store asks them before the dialect and its built-in mapping.
    /// Null means none.
    /// </param>
    public EntityFrameworkInboxStore(
        IDbContextFactory<MsgHatchDbContext> contexts, MsgHatchJson json, IEnumerable<IExceptionClassifier<MsgHatchDbContext>>? classifiers = null)
    {
        ArgumentNullException.ThrowIfNull(contexts);
        ArgumentNullException.ThrowIfNull(json);
        _contexts = new StoreContexts<MsgHatchDbContext>(contexts, classifiers);
        _json = json;
    }

    /// <summary>Gives the tenant store of one key. It reads and writes only the messages of its tenant.</summary>
    /// <param name="key">The tenant key.</param>
    /// <returns>The tenant store.</returns>
    public IInboxStore For(TenantKey key) => new TenantStore(this, key, hostContext: null);

    /// <summary>
    /// Gives the tenant store of one key with the inbox in the transaction of the host (D331, D332). Its
    /// <see cref="IInboxStore.AddAsync"/> adds the row to the context of the host, and does not save, so the
    /// <c>SaveChangesAsync</c> of the host writes the row with the rows of the host. With no save, nothing is stored. An id
    /// that is stored fails that save with the <see cref="DbUpdateException"/> of EF Core. A second add of an id that the
    /// context tracks adds nothing more. Each other member uses the contexts of the factory, as the store of
    /// <see cref="For(TenantKey)"/> does. The model of the context needs <c>MapMsgHatchInbox</c>.
    /// </summary>
    /// <param name="key">The tenant key.</param>
    /// <param name="context">The context of the host.</param>
    /// <returns>The tenant store.</returns>
    public IInboxStore For(TenantKey key, DbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new TenantStore(this, key, context);
    }

    /// <inheritdoc />
    public async ValueTask<FailureOr<ClaimResult<ReceivedMessage>>> ClaimDueAsync(
        int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : await _contexts.RunAsync(
                context => MessageQueries.ClaimAsync(
                    context, context.Inbox, context.Inbox, channel: null, new ClaimArguments(maxCount, nowUtc, nowUtc + lease),
                    row => _json.DeserializeReceived(MessageDocuments.Received(row)), ct),
                ct);

    /// <inheritdoc />
    public ValueTask<Failure?> CompleteAsync(ReceivedMessage message, DateTime triedAtUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        return Update(message, set => set
            .SetProperty(static row => row.Status, nameof(DeliveryStatus.Done))
            .SetProperty(static row => row.TryCount, static row => row.TryCount + 1)
            .SetProperty(static row => row.LastTryAtUtc, triedAtUtc)
            .SetProperty(static row => row.LeaseUntilUtc, (DateTime?)null), ct);
    }

    /// <inheritdoc />
    public ValueTask<Failure?> FailAsync(
        ReceivedMessage message, string error, DateTime triedAtUtc, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        var status = (nextTryAtUtc is null ? DeliveryStatus.Failed : DeliveryStatus.Pending).ToString();
        return Update(message, set => set
            .SetProperty(static row => row.Status, status)
            .SetProperty(static row => row.TryCount, static row => row.TryCount + 1)
            .SetProperty(static row => row.LastTryAtUtc, triedAtUtc)
            .SetProperty(static row => row.NextTryAtUtc, row => nextTryAtUtc ?? row.NextTryAtUtc)
            .SetProperty(static row => row.LeaseUntilUtc, (DateTime?)null)
            .SetProperty(static row => row.LastError, error), ct);
    }

    /// <inheritdoc />
    public async ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return messages.Count == 0 ? 0 : await _contexts.RunAsync<int>(async context => await ReleaseEachAsync(context, messages, nowUtc, ct), ct);
    }

    /// <inheritdoc />
    public async ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) =>
        maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : await _contexts.RunAsync<int>(async context => await MessageQueries.PurgeAsync(context.Inbox, finishedBeforeUtc, maxCount, ct), ct);

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct) =>
        _contexts.RunAsync<int>(async context => await MessageQueries.DeleteTestDataAsync(context.Inbox, ct), ct);

    /// <inheritdoc />
    /// <remarks>
    /// It opens a connection, and reads the table <c>Inbox</c> with a query that gives no row (D441). The query selects a
    /// column, because EF Core sends no SQL for an <c>Any</c> with a filter that is always false.
    /// </remarks>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) =>
        _contexts.RunAsync(
            async context =>
            {
                _ = await context.Inbox.AsNoTracking().Where(static _ => false).Select(static row => row.Sequence).ToListAsync(ct);
                return (Failure?)null;
            },
            ct);

    /// <summary>Runs one update for each claim of a tenant: the messages with the same lease end and tenant (D462).</summary>
    private static async Task<int> ReleaseEachAsync(
        MsgHatchDbContext context, IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct)
    {
        var released = 0;
        foreach (var claim in messages
            .Where(static message => message.Delivery.LeaseUntilUtc is not null)
            .GroupBy(static message => (message.Delivery.LeaseUntilUtc, message.Tenant)))
        {
            var tenant = MessageQueries.Tenant(claim.Key.Tenant);
            var leaseUntilUtc = claim.Key.LeaseUntilUtc;
            string[] ids = [.. claim.Select(static message => MessageQueries.Id(message.Delivery.Id))];
            released += await context.Inbox
                .Where(row => row.TenantId == tenant && row.LeaseUntilUtc == leaseUntilUtc && ids.Contains(row.Id))
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(static row => row.NextTryAtUtc, nowUtc)
                        .SetProperty(static row => row.LeaseUntilUtc, (DateTime?)null)
                        .SetProperty(static row => row.ClaimCount, static row => row.ClaimCount - 1),
                    ct);
        }

        return released;
    }

    private ValueTask<Failure?> Update(
        ReceivedMessage message, Action<Microsoft.EntityFrameworkCore.Query.UpdateSettersBuilder<InboxRow>> setters, CancellationToken ct)
    {
        var tenant = MessageQueries.Tenant(message.Tenant);
        var id = MessageQueries.Id(message.Delivery.Id);
        var leaseUntilUtc = message.Delivery.LeaseUntilUtc;
        return _contexts.RunAsync(
            async context =>
            {
                var stored = context.Inbox.Where(row => row.TenantId == tenant && row.Id == id);
                if (await stored.Where(row => row.LeaseUntilUtc == leaseUntilUtc).ExecuteUpdateAsync(setters, ct) > 0)
                {
                    return null;
                }

                return await stored.AnyAsync(ct)
                    ? new Failure(FailureTypes.Conflict, $"The lease of the claim of the received message {message.Delivery.Id} ended, and another claim has the message now.")
                    : new Failure(FailureTypes.NotFound, $"The inbox has no received message with the id {message.Delivery.Id}.");
            },
            ct);
    }

    private async ValueTask<Failure?> AddAsync(TenantKey key, ReceivedMessage message, DbContext? hostContext, CancellationToken ct)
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

        if (hostContext is not null)
        {
            return Stage(hostContext, MessageRows.Received(message, document.Value));
        }

        return await _contexts.RunAsync(
            async context =>
            {
                var row = MessageRows.Received(message, document.Value);
                await RowWrites.TryAddAsync(
                    context, row, () => context.Inbox.AnyAsync(stored => stored.TenantId == row.TenantId && stored.Id == row.Id, ct), ct);
                return (Failure?)null;
            },
            ct);
    }

    private async ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> QueryAsync(TenantKey key, InboxQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await _contexts.RunAsync<MessagePage<ReceivedMessageSummary>>(
            async context =>
            {
                var filtered = MessageQueries.Filter(
                    context.Inbox, key, query.Ids, query.Status, query.CreatedFromUtc, query.CreatedToUtc, query.DueBeforeUtc, query.IncludeTest, query.After);
                if (query.Type is { } type)
                {
                    filtered = filtered.Where(row => row.ContentType == type.Name);
                }

                return await MessageQueries.PageAsync(
                    filtered.Select(static row => new InboxRow
                    {
                        Sequence = row.Sequence, TenantId = row.TenantId, Id = row.Id, Status = row.Status, TryCount = row.TryCount,
                        MaxTryCount = row.MaxTryCount, CreatedAtUtc = row.CreatedAtUtc, LastTryAtUtc = row.LastTryAtUtc,
                        NextTryAtUtc = row.NextTryAtUtc, LeaseUntilUtc = row.LeaseUntilUtc, ExpiresAtUtc = row.ExpiresAtUtc,
                        LastError = row.LastError, ClaimCount = row.ClaimCount, ContentType = row.ContentType, ContentVersion = row.ContentVersion, Flags = row.Flags,
                    }),
                    query.Limit, SummaryOf, static summary => summary.Delivery, ct);
            },
            ct);
    }

    private ValueTask<FailureOr<ReceivedMessage?>> GetAsync(TenantKey key, Guid id, CancellationToken ct)
    {
        var tenant = MessageQueries.Tenant(key.Tenant);
        var text = MessageQueries.Id(id);
        return _contexts.RunAsync<ReceivedMessage?>(
            async context =>
                await context.Inbox.AsNoTracking().FirstOrDefaultAsync(row => row.TenantId == tenant && row.Id == text, ct) is { } row
                    ? _json.DeserializeReceived(MessageDocuments.Received(row)).ThenIfSuccess(static message => FailureOr<ReceivedMessage?>.ForValue(message))
                    : FailureOr<ReceivedMessage?>.ForValue(null),
            ct);
    }

    private ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TenantKey key, TrafficQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var tenant = MessageQueries.Tenant(key.Tenant);
        var status = query.Status?.ToString();
        return _contexts.RunAsync<IReadOnlyList<MessageCount>>(
            async context =>
            {
                var rows = context.Inbox.Where(row => row.TenantId == tenant);
                rows = query.CreatedFromUtc is { } from ? rows.Where(row => row.CreatedAtUtc >= from) : rows;
                rows = query.CreatedToUtc is { } to ? rows.Where(row => row.CreatedAtUtc < to) : rows;
                rows = status is null ? rows : rows.Where(row => row.Status == status);
                rows = query.IncludeTest ? rows : rows.Where(static row => (row.Flags & MessageQueries.TestBit) == 0);
                var groups = await rows
                    .GroupBy(static row => new { row.ContentType, row.Status, Test = (row.Flags & MessageQueries.TestBit) != 0 })
                    .Select(static group => new
                    {
                        group.Key.ContentType,
                        group.Key.Status,
                        group.Key.Test,
                        Count = group.Count(),
                        OldestDueAtUtc = group.Min(static row => row.Status == MessageQueries.Pending ? (DateTime?)row.NextTryAtUtc : null),
                    })
                    .ToListAsync(ct);
                IReadOnlyList<MessageCount> counts = [.. groups.Select(static group => new MessageCount
                {
                    Type = new MessageType(group.ContentType),
                    Channel = null,
                    Status = Enum.Parse<DeliveryStatus>(group.Status),
                    Test = group.Test,
                    Count = group.Count,
                    OldestDueAtUtc = group.OldestDueAtUtc,
                })];
                return FailureOr<IReadOnlyList<MessageCount>>.ForValue(counts);
            },
            ct);
    }

    /// <summary>
    /// Cancels the cancellable messages of the ids (D110). The write finds the rows by the <c>Sequence</c> values that the store
    /// read, so its plan has no reason to go through an index with another order, and two parallel cancels lock their rows in
    /// the same order (D622).
    /// </summary>
    private ValueTask<FailureOr<int>> CancelAsync(TenantKey key, IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return _contexts.RunAsync<int>(
            async context =>
            {
                var sequences = await MessageQueries.OfIds(context.Inbox, key, ids).Select(static row => row.Sequence).ToListAsync(ct);
                return await MessageQueries.Cancellable(context.Inbox.Where(row => sequences.Contains(row.Sequence)), nowUtc).ExecuteUpdateAsync(
                    static set => set
                        .SetProperty(static row => row.Status, nameof(DeliveryStatus.Cancelled))
                        .SetProperty(static row => row.LeaseUntilUtc, (DateTime?)null),
                    ct);
            },
            ct);
    }

    /// <summary>
    /// Adds the inbox row to the change tracker of the context of the host, when it tracks no row of the key yet. It runs no
    /// detection of the changes of the host, and gives <see cref="FailureTypes.NotFound"/> for a model with no inbox (E-16 of D385).
    /// </summary>
    private static Failure? Stage(DbContext hostContext, InboxRow row)
    {
        if (hostContext.Model.FindEntityType(typeof(InboxRow)) is null)
        {
            return new Failure(FailureTypes.NotFound, $"The model of {hostContext.GetType().Name} must have the inbox. Call modelBuilder.MapMsgHatchInbox(this) in its OnModelCreating.");
        }

        var tracker = hostContext.ChangeTracker;
        var detectsChanges = tracker.AutoDetectChangesEnabled;
        tracker.AutoDetectChangesEnabled = false;
        try
        {
            if (!tracker.Entries<InboxRow>().Any(entry => entry.Entity.TenantId == row.TenantId && entry.Entity.Id == row.Id))
            {
                hostContext.Add(row);
            }

            return null;
        }
        finally
        {
            tracker.AutoDetectChangesEnabled = detectsChanges;
        }
    }

    private static ReceivedMessageSummary SummaryOf(InboxRow row) =>
        new()
        {
            Delivery = MessageQueries.DeliveryOf(row),
            Tenant = MessageQueries.TenantOf(row.TenantId),
            Type = new MessageType(row.ContentType),
            ContentVersion = row.ContentVersion,
            Flags = (MessageFlags)row.Flags,
        };

    private sealed class TenantStore(EntityFrameworkInboxStore store, TenantKey key, DbContext? hostContext) : IInboxStore
    {
        public ValueTask<Failure?> AddAsync(ReceivedMessage message, CancellationToken ct) => store.AddAsync(key, message, hostContext, ct);

        public ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> QueryAsync(InboxQuery query, CancellationToken ct) =>
            store.QueryAsync(key, query, ct);

        public ValueTask<FailureOr<ReceivedMessage?>> GetAsync(Guid id, CancellationToken ct) => store.GetAsync(key, id, ct);

        public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) =>
            store.CountAsync(key, query, ct);

        public ValueTask<FailureOr<int>> RetryAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, int addedTries, CancellationToken ct) =>
            store._contexts.RunAsync<int>(async context => await MessageQueries.RetryAsync(context.Inbox, key, ids, nowUtc, addedTries, ct), ct);

        public ValueTask<FailureOr<int>> CancelAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct) =>
            store.CancelAsync(key, ids, nowUtc, ct);
    }
}
