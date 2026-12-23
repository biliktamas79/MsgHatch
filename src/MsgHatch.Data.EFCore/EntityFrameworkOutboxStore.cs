using System.Text;
using Microsoft.EntityFrameworkCore;
using MsgHatch.Data.EFCore.Messages;
using MsgHatch.Data.EFCore.Model;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Data.EFCore;

/// <summary>
/// The outbox on EF Core (section 4.5, D120, D318): one row of the table <c>Outbox</c> for each outgoing message,
/// with the columns of its delivery state, its channel envelope and its route trace as JSON (D143), and its publish tries
/// as the JSON array <c>Tries</c> (D27), which the store writes in C#. The table <c>ChannelState</c> has the
/// insert-only state rows of each channel, with the key <c>(Channel, Version)</c> (D106, D277).
/// Each operation makes its own context through the pooled factory (D130). It is the dispatch store of all tenants,
/// and <see cref="For"/> gives the tenant store of one key.
/// </summary>
public sealed class EntityFrameworkOutboxStore
    : IOutboxDispatchStore, IOutboxHousekeepingStore, IChannelStateStore, IStoreHealthCheck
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
    public EntityFrameworkOutboxStore(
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
    public IOutboxStore For(TenantKey key) => new TenantStore(this, key);

    /// <inheritdoc />
    public async ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync(
        ChannelId channel, int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct) =>
        maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : await _contexts.RunAsync(
                async context =>
                {
                    if ((await LatestStateAsync(context, channel, ct))?.ToDown() is { } down)
                    {
                        return new ClaimResult<OutgoingMessage>([], NextDueAtUtc: null, down);
                    }

                    return await MessageQueries.ClaimAsync(
                        context, context.Outbox, context.Outbox.Where(row => row.Channel == channel.Name), channel.Name,
                        new ClaimArguments(maxCount, nowUtc, nowUtc + lease), row => _json.DeserializeOutgoing(MessageDocuments.Outgoing(row)), ct);
                },
                ct);

    /// <inheritdoc />
    public ValueTask<Failure?> RecordTryAsync(
        OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(publishTry);
        var id = MessageQueries.Id(message.Delivery.Id);
        return _contexts.RunAsync(
            async context =>
            {
                while (await context.Outbox.AsNoTracking().Where(row => row.Id == id)
                    .Select(static row => new StoredTries(row.Sequence, row.TryCount, row.Tries)).FirstOrDefaultAsync(ct) is { } stored)
                {
                    if (stored.TryCount != publishTry.TryNumber - 1
                        || await TryRecordAsync(context.Outbox, stored, publishTry, nextTryAtUtc, ct))
                    {
                        return null;
                    }
                }

                return new Failure(FailureTypes.NotFound, $"The outbox has no outgoing message with the id {message.Delivery.Id}.");
            },
            ct);
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) => Count(tenant: null, query, ct);

    /// <inheritdoc />
    public async ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return messages.Count == 0 ? 0 : await _contexts.RunAsync<int>(async context => await ReleaseEachAsync(context, messages, nowUtc, ct), ct);
    }

    /// <inheritdoc />
    public async ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct) =>
        maxCount < 1
            ? new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}.")
            : await _contexts.RunAsync<int>(async context => await MessageQueries.PurgeAsync(context.Outbox, finishedBeforeUtc, maxCount, ct), ct);

    /// <summary>Runs one update for each claim: the messages with the same lease end (D462).</summary>
    private static async Task<int> ReleaseEachAsync(
        MsgHatchDbContext context, IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct)
    {
        var released = 0;
        foreach (var claim in messages
            .Where(static message => message.Delivery.LeaseUntilUtc is not null)
            .GroupBy(static message => message.Delivery.LeaseUntilUtc))
        {
            var leaseUntilUtc = claim.Key;
            string[] ids = [.. claim.Select(static message => MessageQueries.Id(message.Delivery.Id))];
            released += await context.Outbox
                .Where(row => row.LeaseUntilUtc == leaseUntilUtc && ids.Contains(row.Id))
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(static row => row.NextTryAtUtc, nowUtc)
                        .SetProperty(static row => row.LeaseUntilUtc, (DateTime?)null)
                        .SetProperty(static row => row.ClaimCount, static row => row.ClaimCount - 1),
                    ct);
        }

        return released;
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct) =>
        _contexts.RunAsync<int>(async context => await MessageQueries.DeleteTestDataAsync(context.Outbox, ct), ct);

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> GetDownChannelsAsync(CancellationToken ct) =>
        _contexts.RunAsync<IReadOnlyList<ChannelDown>>(
            async context =>
            {
                var rows = await context.ChannelStates.AsNoTracking()
                    .Where(row => row.Kind == nameof(ChannelStateKind.Down)
                        && row.Version == context.ChannelStates.Where(other => other.Channel == row.Channel).Max(static other => other.Version))
                    .ToListAsync(ct);
                IReadOnlyList<ChannelDown> downs = [.. rows.Select(static row => StateOf(row).ToDown()!)];
                return FailureOr<IReadOnlyList<ChannelDown>>.ForValue(downs);
            },
            ct);

    /// <inheritdoc />
    public ValueTask<FailureOr<bool>> SetChannelDownAsync(ChannelDown down, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(down);
        return _contexts.RunAsync(
            async context => await ChannelState.ChangeAsync(
                async token => await LatestStateAsync(context, down.Channel, token), latest => ChannelState.AfterDown(latest, down),
                async (row, token) => await TryAddStateAsync(context, row, token), ct),
            ct);
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<ChannelState>>> GetChannelStatesAsync(DateTime fromUtc, CancellationToken ct) =>
        _contexts.RunAsync<IReadOnlyList<ChannelState>>(
            async context =>
            {
                var rows = await context.ChannelStates.AsNoTracking()
                    .Where(row => row.SinceUtc >= fromUtc || row.Version == context.ChannelStates
                        .Where(other => other.Channel == row.Channel && other.SinceUtc < fromUtc).Max(static other => (int?)other.Version))
                    .OrderByDescending(static row => row.SinceUtc).ThenBy(static row => row.Channel).ThenByDescending(static row => row.Version)
                    .ToListAsync(ct);
                IReadOnlyList<ChannelState> states = [.. rows.Select(StateOf)];
                return FailureOr<IReadOnlyList<ChannelState>>.ForValue(states);
            },
            ct);

    /// <inheritdoc />
    public ValueTask<FailureOr<bool>> SetChannelUpAsync(ChannelId channel, ChannelDownReason? reason, DateTime upAtUtc, CancellationToken ct) =>
        _contexts.RunAsync(
            async context => await ChannelState.ChangeAsync(
                async token => await LatestStateAsync(context, channel, token), latest => ChannelState.AfterUp(latest, channel, reason, upAtUtc),
                async (row, token) => await TryAddStateAsync(context, row, token), ct),
            ct);

    /// <inheritdoc />
    public ValueTask<FailureOr<bool>> TryStartChannelCheckAsync(
        ChannelId channel, DateTime nowUtc, DateTime nextCheckAtUtc, CancellationToken ct) =>
        _contexts.RunAsync<bool>(
            async context => await LatestStateAsync(context, channel, ct) is { } latest && await context.ChannelStates
                .Where(row => row.Channel == channel.Name && row.Version == latest.Version && row.Kind == nameof(ChannelStateKind.Down)
                    && row.Reason == nameof(ChannelDownReason.Errors) && row.NextCheckAtUtc <= nowUtc)
                .ExecuteUpdateAsync(set => set.SetProperty(static row => row.NextCheckAtUtc, nextCheckAtUtc), ct) > 0,
            ct);

    /// <inheritdoc />
    /// <remarks>
    /// It opens a connection, and reads the table <c>Outbox</c> with a query that gives no row (D441). The query selects a
    /// column, because EF Core sends no SQL for an <c>Any</c> with a filter that is always false.
    /// </remarks>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) =>
        _contexts.RunAsync(
            async context =>
            {
                _ = await context.Outbox.AsNoTracking().Where(static _ => false).Select(static row => row.Sequence).ToListAsync(ct);
                return (Failure?)null;
            },
            ct);

    /// <summary>
    /// Writes the try and the delivery state after it, only when the stored <c>TryCount</c> is still the count that the
    /// store read. A false result means that another writer changed the row first (section 4.5, D27). The write finds the row
    /// by the <c>Sequence</c> that the store read, so it locks only its row (D622).
    /// </summary>
    private static async Task<bool> TryRecordAsync(
        IQueryable<OutboxRow> rows, StoredTries stored, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        var status = publishTry.StatusAfter(nextTryAtUtc);
        var tries = PublishTries.Append(stored.Tries, publishTry);
        var lastError = publishTry.ErrorText();
        return await rows.Where(row => row.Sequence == stored.Sequence && row.TryCount == stored.TryCount).ExecuteUpdateAsync(
            set =>
            {
                set.SetProperty(static row => row.Tries, tries)
                    .SetProperty(static row => row.Status, status.ToString())
                    .SetProperty(static row => row.TryCount, publishTry.TryNumber)
                    .SetProperty(static row => row.LastTryAtUtc, publishTry.FinishedAtUtc)
                    .SetProperty(static row => row.LeaseUntilUtc, (DateTime?)null)
                    .SetProperty(static row => row.LastError, lastError);
                if (status == DeliveryStatus.Pending && nextTryAtUtc is { } next)
                {
                    set.SetProperty(static row => row.NextTryAtUtc, next);
                }
            },
            ct) > 0;
    }

    private static async Task<ChannelState?> LatestStateAsync(MsgHatchDbContext context, ChannelId channel, CancellationToken ct) =>
        await context.ChannelStates.AsNoTracking().Where(row => row.Channel == channel.Name).OrderByDescending(static row => row.Version)
            .FirstOrDefaultAsync(ct) is { } row ? StateOf(row) : null;

    /// <summary>Inserts a state row on the key of the channel and the version. A stored version keeps its row, and gives false (D277).</summary>
    private static Task<bool> TryAddStateAsync(MsgHatchDbContext context, ChannelState state, CancellationToken ct) =>
        RowWrites.TryAddAsync(
            context,
            new ChannelStateRow
            {
                Channel = state.Channel.Name, Version = state.Version, Kind = state.Kind.ToString(), SinceUtc = state.SinceUtc,
                PreviousKind = state.PreviousKind?.ToString(), PreviousDurationMs = (long?)state.PreviousDuration?.TotalMilliseconds,
                Reason = state.Reason?.ToString(), NextCheckAtUtc = state.NextCheckAtUtc, ErrorCode = state.ErrorCode, ErrorName = state.ErrorName,
                Note = state.Note,
            },
            () => context.ChannelStates.AnyAsync(row => row.Channel == state.Channel.Name && row.Version == state.Version, ct),
            ct);

    /// <exception cref="ArgumentException">The row has an invalid channel name, kind, or reason.</exception>
    private static ChannelState StateOf(ChannelStateRow row) =>
        new()
        {
            Channel = new ChannelId(row.Channel),
            Version = row.Version,
            Kind = Enum.Parse<ChannelStateKind>(row.Kind),
            SinceUtc = row.SinceUtc,
            PreviousKind = row.PreviousKind is { } previousKind ? Enum.Parse<ChannelStateKind>(previousKind) : null,
            PreviousDuration = row.PreviousDurationMs is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : null,
            Reason = row.Reason is { } reason ? Enum.Parse<ChannelDownReason>(reason) : null,
            NextCheckAtUtc = row.NextCheckAtUtc,
            ErrorCode = row.ErrorCode,
            ErrorName = row.ErrorName,
            Note = row.Note,
        };

    private async ValueTask<Failure?> AddAsync(TenantKey key, IReadOnlyList<OutgoingMessage> messages, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (messages.Any(message => message.Tenant != key.Tenant))
        {
            return new Failure(FailureTypes.ValidationFailed, "The tenant of each outgoing message must be the tenant of the store key. Add the messages through the store of their tenant.");
        }

        var documents = new List<(OutgoingMessage Message, byte[] Document)>(messages.Count);
        foreach (var message in messages)
        {
            var document = _json.Serialize(message);
            if (document.IsFailure)
            {
                return document.Failure;
            }

            documents.Add((message, document.Value));
        }

        return await _contexts.RunAsync(
            async context =>
            {
                await AddWithNoStoredIdAsync(
                    context, [.. documents.Select(static item => MessageRows.Outgoing(item.Message, item.Document)).DistinctBy(static row => row.Id)], ct);
                return (Failure?)null;
            },
            ct);
    }

    /// <summary>
    /// Adds the rows in one transaction, in the order of the batch, so their <c>Sequence</c> keeps that order (D144). The
    /// rows have different ids. When a row has a stored id, the store adds the rows with no stored id in a new transaction,
    /// because some databases, for example PostgreSQL, end a transaction after an error (D318).
    /// </summary>
    private static Task AddWithNoStoredIdAsync(MsgHatchDbContext context, IReadOnlyList<OutboxRow> rows, CancellationToken ct) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            var missing = rows;
            while (missing.Count > 0)
            {
                try
                {
                    await AddInOneTransactionAsync(context, missing, ct);
                    return;
                }
                catch (DbUpdateException)
                {
                    context.ChangeTracker.Clear();
                    var stillMissing = await WithNoStoredIdAsync(context, missing, ct);
                    if (stillMissing.Count == missing.Count)
                    {
                        throw;
                    }

                    missing = stillMissing;
                }
            }
        });

    /// <summary>
    /// Inserts the rows one by one in one transaction. A row of a failed transaction gets a new <c>Sequence</c>. The
    /// store detaches each row after its save, so each save detects the changes of one row (E-2).
    /// </summary>
    private static async Task AddInOneTransactionAsync(MsgHatchDbContext context, IReadOnlyList<OutboxRow> rows, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        foreach (var row in rows)
        {
            row.Sequence = default;
            context.Outbox.Add(row);
            await context.SaveChangesAsync(ct);
            context.Entry(row).State = EntityState.Detached;
        }

        await transaction.CommitAsync(ct);
    }

    private static async Task<IReadOnlyList<OutboxRow>> WithNoStoredIdAsync(MsgHatchDbContext context, IReadOnlyList<OutboxRow> rows, CancellationToken ct)
    {
        string[] ids = [.. rows.Select(static row => row.Id)];
        var stored = await context.Outbox.Where(row => ids.Contains(row.Id)).Select(static row => row.Id).ToListAsync(ct);
        return [.. rows.Where(row => !stored.Contains(row.Id))];
    }

    private async ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> QueryAsync(TenantKey key, OutboxQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await _contexts.RunAsync<MessagePage<OutgoingMessageSummary>>(
            async context =>
            {
                var filtered = MessageQueries.Filter(
                    context.Outbox, key, query.Ids, query.Status, query.CreatedFromUtc, query.CreatedToUtc, query.DueBeforeUtc, query.IncludeTest, query.After);
                if (query.Type is { } type)
                {
                    filtered = filtered.Where(row => row.MessageType == type.Name);
                }

                if (query.Channel is { } channel)
                {
                    filtered = filtered.Where(row => row.Channel == channel.Name);
                }

                if (query.Target is { } target)
                {
                    var kind = target.Kind.ToString();
                    filtered = filtered.Where(row => row.TargetKind == kind && row.TargetId == target.Id);
                }

                if (query.SourceMessageId is { } source)
                {
                    var sourceId = MessageQueries.Id(source);
                    filtered = filtered.Where(row => row.SourceMessageId == sourceId);
                }

                return await MessageQueries.PageAsync(
                    filtered.Select(static row => new OutboxRow
                    {
                        Sequence = row.Sequence, TenantId = row.TenantId, Id = row.Id, Status = row.Status, TryCount = row.TryCount,
                        MaxTryCount = row.MaxTryCount, CreatedAtUtc = row.CreatedAtUtc, LastTryAtUtc = row.LastTryAtUtc,
                        NextTryAtUtc = row.NextTryAtUtc, LeaseUntilUtc = row.LeaseUntilUtc, ExpiresAtUtc = row.ExpiresAtUtc,
                        LastError = row.LastError, ClaimCount = row.ClaimCount, SourceMessageId = row.SourceMessageId, MessageType = row.MessageType, Channel = row.Channel,
                        TargetKind = row.TargetKind, TargetId = row.TargetId, ContentType = row.ContentType,
                        ContentVersion = row.ContentVersion, Flags = row.Flags,
                    }),
                    query.Limit, SummaryOf, static summary => summary.Delivery, ct);
            },
            ct);
    }

    private ValueTask<FailureOr<OutgoingMessageHistory?>> GetAsync(TenantKey key, Guid id, CancellationToken ct)
    {
        var tenant = MessageQueries.Tenant(key.Tenant);
        var text = MessageQueries.Id(id);
        return _contexts.RunAsync<OutgoingMessageHistory?>(
            async context =>
            {
                if (await context.Outbox.AsNoTracking().FirstOrDefaultAsync(row => row.TenantId == tenant && row.Id == text, ct) is not { } row)
                {
                    return FailureOr<OutgoingMessageHistory?>.ForValue(null);
                }

                var message = _json.DeserializeOutgoing(MessageDocuments.Outgoing(row));
                var tries = MsgHatchJson.DeserializeTries(id, Encoding.UTF8.GetBytes(row.Tries));
                return message.Failure ?? tries.Failure ?? (FailureOr<OutgoingMessageHistory?>)new OutgoingMessageHistory(message.Value, tries.Value);
            },
            ct);
    }

    /// <param name="tenant">The key of a tenant store, or null for all tenants.</param>
    /// <param name="query">The filters.</param>
    /// <param name="ct">The cancel token.</param>
    private ValueTask<FailureOr<IReadOnlyList<MessageCount>>> Count(TenantKey? tenant, TrafficQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var tenantId = tenant is { } key ? MessageQueries.Tenant(key.Tenant) : null;
        var status = query.Status?.ToString();
        return _contexts.RunAsync<IReadOnlyList<MessageCount>>(
            async context =>
            {
                var rows = context.Outbox.AsQueryable();
                rows = tenantId is null ? rows : rows.Where(row => row.TenantId == tenantId);
                rows = query.CreatedFromUtc is { } from ? rows.Where(row => row.CreatedAtUtc >= from) : rows;
                rows = query.CreatedToUtc is { } to ? rows.Where(row => row.CreatedAtUtc < to) : rows;
                rows = status is null ? rows : rows.Where(row => row.Status == status);
                rows = query.IncludeTest ? rows : rows.Where(static row => (row.Flags & MessageQueries.TestBit) == 0);
                var groups = await rows
                    .GroupBy(static row => new { row.MessageType, row.Channel, row.Status, Test = (row.Flags & MessageQueries.TestBit) != 0 })
                    .Select(static group => new
                    {
                        group.Key.MessageType,
                        group.Key.Channel,
                        group.Key.Status,
                        group.Key.Test,
                        Count = group.Count(),
                        OldestDueAtUtc = group.Min(static row => row.Status == MessageQueries.Pending ? (DateTime?)row.NextTryAtUtc : null),
                    })
                    .ToListAsync(ct);
                IReadOnlyList<MessageCount> counts = [.. groups.Select(static group => new MessageCount
                {
                    Type = new MessageType(group.MessageType),
                    Channel = new ChannelId(group.Channel),
                    Status = Enum.Parse<DeliveryStatus>(group.Status),
                    Test = group.Test,
                    Count = group.Count,
                    OldestDueAtUtc = group.OldestDueAtUtc,
                })];
                return FailureOr<IReadOnlyList<MessageCount>>.ForValue(counts);
            },
            ct);
    }

    private ValueTask<FailureOr<int>> CancelAsync(TenantKey key, IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return _contexts.RunAsync<int>(
            async context =>
            {
                var cancelled = 0;
                foreach (var id in ids)
                {
                    cancelled += await TryCancelAsync(context.Outbox, key, id, nowUtc, ct) ? 1 : 0;
                }

                return cancelled;
            },
            ct);
    }

    /// <summary>
    /// Cancels the message while it is cancellable, and records the cancelled try with the next try number (D110). The
    /// write has the condition of the <c>TryCount</c> that the store read, so a change of another writer makes the store
    /// read the row again. The write finds the row by the <c>Sequence</c> that the store read, so it locks only the row
    /// through the primary key, and two parallel cancels cannot lock rows in opposite orders (D621). The read has no filter on
    /// the status and the lease, and the store checks them in C# (D622).
    /// </summary>
    private static async Task<bool> TryCancelAsync(IQueryable<OutboxRow> rows, TenantKey key, Guid id, DateTime nowUtc, CancellationToken ct)
    {
        while (await MessageQueries.OfIds(rows, key, [id]).AsNoTracking()
            .Select(static row => new StoredCancel(row.Sequence, row.Status, row.LeaseUntilUtc, row.TryCount, row.Tries)).FirstOrDefaultAsync(ct) is { } stored
            && MessageQueries.IsCancellable(stored.Status, stored.LeaseUntilUtc, nowUtc))
        {
            var tryCount = stored.TryCount + 1;
            var tries = PublishTries.Append(stored.Tries, PublishTry.Cancel(id, tryCount, nowUtc));
            var changed = await MessageQueries.Cancellable(rows.Where(row => row.Sequence == stored.Sequence && row.TryCount == stored.TryCount), nowUtc).ExecuteUpdateAsync(
                set => set
                    .SetProperty(static row => row.Status, nameof(DeliveryStatus.Cancelled))
                    .SetProperty(static row => row.LeaseUntilUtc, (DateTime?)null)
                    .SetProperty(static row => row.TryCount, tryCount)
                    .SetProperty(static row => row.LastTryAtUtc, nowUtc)
                    .SetProperty(static row => row.Tries, tries),
                ct);
            if (changed > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static OutgoingMessageSummary SummaryOf(OutboxRow row) =>
        new()
        {
            Delivery = MessageQueries.DeliveryOf(row),
            SourceMessageId = Guid.Parse(row.SourceMessageId),
            Tenant = MessageQueries.TenantOf(row.TenantId),
            Type = new MessageType(row.MessageType),
            Channel = new ChannelId(row.Channel),
            Target = new DeliveryTarget(Enum.Parse<DeliveryTargetKind>(row.TargetKind), row.TargetId),
            ContentType = row.ContentType,
            ContentVersion = row.ContentVersion,
            Flags = (MessageFlags)row.Flags,
        };

    private sealed record StoredTries(long Sequence, int TryCount, string Tries);

    private sealed record StoredCancel(long Sequence, string Status, DateTime? LeaseUntilUtc, int TryCount, string Tries);

    private sealed class TenantStore(EntityFrameworkOutboxStore store, TenantKey key) : IOutboxStore
    {
        public ValueTask<Failure?> AddAsync(IReadOnlyList<OutgoingMessage> messages, CancellationToken ct) => store.AddAsync(key, messages, ct);

        public ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> QueryAsync(OutboxQuery query, CancellationToken ct) =>
            store.QueryAsync(key, query, ct);

        public ValueTask<FailureOr<OutgoingMessageHistory?>> GetAsync(Guid id, CancellationToken ct) => store.GetAsync(key, id, ct);

        public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) => store.Count(key, query, ct);

        public ValueTask<FailureOr<int>> RetryAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, int addedTries, CancellationToken ct) =>
            store._contexts.RunAsync<int>(async context => await MessageQueries.RetryAsync(context.Outbox, key, ids, nowUtc, addedTries, ct), ct);

        public ValueTask<FailureOr<int>> CancelAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct) =>
            store.CancelAsync(key, ids, nowUtc, ct);
    }
}
