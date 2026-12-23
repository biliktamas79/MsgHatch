using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;

namespace MsgHatch.Data.EFCore.Messages;

/// <summary>
/// The operations that the inbox and the outbox share: the claim (D103, D144, D318), the filters and the page of a query
/// (D112), the retry (D111), the purge in ranges and chunks (D128, D521), and the values of a row.
/// </summary>
internal static class MessageQueries
{
    public const string Pending = nameof(DeliveryStatus.Pending);

    private const string _failed = nameof(DeliveryStatus.Failed);

    public const long TestBit = (long)MessageFlags.Test;

    /// <summary>The most rows of one delete statement of a purge, below the lock escalation of SQL Server at about 5,000 locks (D521).</summary>
    private const int _purgeChunkSize = 1000;

    private static readonly string[] _finalStatuses = [nameof(DeliveryStatus.Done), _failed, nameof(DeliveryStatus.Cancelled)];

    public static string Id(Guid id) => id.ToString("D");

    public static string Tenant(TenantId? tenant) => tenant?.Value ?? string.Empty;

    public static TenantId? TenantOf(string text) => text.Length == 0 ? null : new TenantId(text);

    /// <exception cref="FormatException">The row has an invalid id.</exception>
    /// <exception cref="ArgumentException">The row has an invalid status.</exception>
    public static DeliveryState DeliveryOf(MessageRow row) =>
        new()
        {
            Id = Guid.Parse(row.Id),
            Status = Enum.Parse<DeliveryStatus>(row.Status),
            TryCount = row.TryCount,
            MaxTryCount = row.MaxTryCount,
            CreatedAtUtc = row.CreatedAtUtc,
            LastTryAtUtc = row.LastTryAtUtc,
            NextTryAtUtc = row.NextTryAtUtc,
            LeaseUntilUtc = row.LeaseUntilUtc,
            ExpiresAtUtc = row.ExpiresAtUtc,
            LastError = row.LastError,
            ClaimCount = row.ClaimCount,
        };

    /// <summary>
    /// Claims the due rows (D318), and returns their messages in the claim order: the due time before the lease, then
    /// <c>Sequence</c> (D144). The end of the lease is the next due time of a claimed row (D103). A row that the code
    /// cannot read stays out of the result: a transient error keeps it leased for a newer instance (section 4.13), and a
    /// permanent error fails it.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="table">The message table.</param>
    /// <param name="rows">The rows that the claim can take: each row of the inbox, or the rows of one channel of the outbox.</param>
    /// <param name="channel">The channel of the outbox claim, or null for the inbox.</param>
    /// <param name="claim">The values of the claim.</param>
    /// <param name="read">Reads the message of a claimed row.</param>
    /// <param name="ct">The cancel token.</param>
    public static async ValueTask<FailureOr<ClaimResult<T>>> ClaimAsync<TRow, T>(
        DbContext context, DbSet<TRow> table, IQueryable<TRow> rows, string? channel, ClaimArguments claim, Func<TRow, FailureOr<T>> read,
        CancellationToken ct)
        where TRow : MessageRow
    {
        var claimed = await MessageClaims.ClaimAsync(context, table, rows, channel, claim, ct);
        var messages = new List<T>(claimed.Count);
        foreach (var row in claimed.OrderBy(static row => row.ClaimedDueAtUtc).ThenBy(static row => row.Sequence))
        {
            var message = read(row);
            if (message.IsFailure)
            {
                await SetAsideAsync(rows, row.Sequence, message.Failure!, ct);
                continue;
            }

            messages.Add(message.Value);
        }

        var nextDueAtUtc = claimed.Count < claim.MaxCount ? await NextDueAsync(rows, ct) : claim.NowUtc;
        return new ClaimResult<T>(messages, nextDueAtUtc);
    }

    public static Task<DateTime?> NextDueAsync<TRow>(IQueryable<TRow> rows, CancellationToken ct)
        where TRow : MessageRow =>
        rows.Where(static row => row.Status == Pending).MinAsync(static row => (DateTime?)row.NextTryAtUtc, ct);

    /// <summary>Filters the rows of a query with the filters that the inbox and the outbox share, and with the cursor of the page (D112).</summary>
    [SuppressMessage("Globalization", "CA1309", Justification = "EF Core translates string.Compare to SQL, where the binary collation compares ordinally.")]
    public static IQueryable<TRow> Filter<TRow>(
        IQueryable<TRow> rows, TenantKey key, IReadOnlyList<Guid>? ids, DeliveryStatus? status, DateTime? createdFromUtc,
        DateTime? createdToUtc, DateTime? dueBeforeUtc, bool includeTest, MessageCursor? after)
        where TRow : MessageRow
    {
        var tenant = Tenant(key.Tenant);
        var filtered = rows.Where(row => row.TenantId == tenant);
        if (ids is not null)
        {
            string[] texts = [.. ids.Select(Id)];
            filtered = filtered.Where(row => texts.Contains(row.Id));
        }

        if (status is { } value)
        {
            var text = value.ToString();
            filtered = filtered.Where(row => row.Status == text);
        }

        if (createdFromUtc is { } from)
        {
            filtered = filtered.Where(row => row.CreatedAtUtc >= from);
        }

        if (createdToUtc is { } to)
        {
            filtered = filtered.Where(row => row.CreatedAtUtc < to);
        }

        if (dueBeforeUtc is { } dueBefore)
        {
            filtered = filtered.Where(row => row.Status == Pending && row.NextTryAtUtc < dueBefore);
        }

        if (!includeTest)
        {
            filtered = filtered.Where(static row => (row.Flags & TestBit) == 0);
        }

        if (after is { } cursor)
        {
            var createdAtUtc = cursor.CreatedAtUtc;
            var id = Id(cursor.Id);
            filtered = filtered.Where(row => row.CreatedAtUtc < createdAtUtc || (row.CreatedAtUtc == createdAtUtc && string.Compare(row.Id, id) < 0));
        }

        return filtered;
    }

    /// <summary>Reads one page newest first: <c>CreatedAtUtc</c> descending, then the id descending (D112).</summary>
    public static async Task<MessagePage<T>> PageAsync<TRow, T>(
        IQueryable<TRow> filtered, int limit, Func<TRow, T> summary, Func<T, DeliveryState> delivery, CancellationToken ct)
        where TRow : MessageRow
    {
        var rows = await filtered.OrderByDescending(static row => row.CreatedAtUtc).ThenByDescending(static row => row.Id).Take(limit).ToListAsync(ct);
        List<T> items = [.. rows.Select(summary)];
        return new MessagePage<T>(items, items.Count > 0 && items.Count == limit ? MessageCursor.Of(delivery(items[^1])) : null);
    }

    /// <summary>Makes the failed and the pending messages of the ids due now, when no lease is active and the message has not expired (D111).</summary>
    public static Task<int> RetryAsync<TRow>(
        IQueryable<TRow> rows, TenantKey key, IReadOnlyList<Guid> ids, DateTime nowUtc, int addedTries, CancellationToken ct)
        where TRow : MessageRow
    {
        ArgumentNullException.ThrowIfNull(ids);
        var tenant = Tenant(key.Tenant);
        string[] texts = [.. ids.Select(Id)];
        return rows
            .Where(row => row.TenantId == tenant && texts.Contains(row.Id) && (row.Status == _failed || row.Status == Pending)
                && (row.LeaseUntilUtc == null || row.LeaseUntilUtc <= nowUtc) && (row.ExpiresAtUtc == null || row.ExpiresAtUtc > nowUtc))
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(static row => row.MaxTryCount, row => row.Status == _failed ? row.TryCount + addedTries : row.MaxTryCount)
                    .SetProperty(static row => row.ClaimCount, static row => row.Status == _failed ? row.TryCount : row.ClaimCount)
                    .SetProperty(static row => row.Status, Pending)
                    .SetProperty(static row => row.NextTryAtUtc, nowUtc)
                    .SetProperty(static row => row.LeaseUntilUtc, (DateTime?)null),
                ct);
    }

    /// <summary>
    /// The rows of the ids of one tenant. No write changes the columns of this filter, so a read with only this filter has no
    /// reason to go through an index whose entries a write changes, and cannot deadlock with that write (D622).
    /// </summary>
    public static IQueryable<TRow> OfIds<TRow>(IQueryable<TRow> rows, TenantKey key, IReadOnlyList<Guid> ids)
        where TRow : MessageRow
    {
        ArgumentNullException.ThrowIfNull(ids);
        var tenant = Tenant(key.Tenant);
        string[] texts = [.. ids.Select(Id)];
        return rows.Where(row => row.TenantId == tenant && texts.Contains(row.Id));
    }

    /// <summary>
    /// The pending rows with no active lease, which a cancel changes (D110). A cancel gives the rows of the <c>Sequence</c>
    /// values that it read, so that its write finds them through the primary key (D621, D622).
    /// </summary>
    public static IQueryable<TRow> Cancellable<TRow>(IQueryable<TRow> rows, DateTime nowUtc)
        where TRow : MessageRow =>
        rows.Where(row => row.Status == Pending && (row.LeaseUntilUtc == null || row.LeaseUntilUtc <= nowUtc));

    /// <summary>The rule of <see cref="Cancellable"/> for the values of a row that the store read.</summary>
    public static bool IsCancellable(string status, DateTime? leaseUntilUtc, DateTime nowUtc) =>
        status == Pending && (leaseUntilUtc is null || leaseUntilUtc <= nowUtc);

    /// <summary>
    /// Deletes up to <paramref name="maxCount"/> finished rows that finished before a time (D128), one range after the other
    /// (D521): for each final status, the rows with a try in the order of their last try, and then the rows with no try in the
    /// order of their creation. The purge index <c>(Status, LastTryAtUtc, CreatedAtUtc)</c> gives each range in its order. The
    /// range with no try also orders by the null <c>LastTryAtUtc</c>, because MySQL and PostgreSQL see no constant in
    /// <c>IS NULL</c> and else sort (D532). Each statement commits alone, so an exception keeps the deletes of the statements
    /// before.
    /// </summary>
    public static async Task<int> PurgeAsync<TRow>(IQueryable<TRow> rows, DateTime finishedBeforeUtc, int maxCount, CancellationToken ct)
        where TRow : MessageRow
    {
        var deleted = 0;
        foreach (var status in _finalStatuses)
        {
            deleted += await DeleteInChunksAsync(WithATry(rows, status, finishedBeforeUtc), maxCount - deleted, ct);
            deleted += await DeleteInChunksAsync(WithNoTry(rows, status, finishedBeforeUtc), maxCount - deleted, ct);
        }

        return deleted;
    }

    public static Task<int> DeleteTestDataAsync<TRow>(IQueryable<TRow> rows, CancellationToken ct)
        where TRow : MessageRow =>
        rows.Where(static row => (row.Flags & TestBit) != 0).ExecuteDeleteAsync(ct);

    private static IQueryable<TRow> WithATry<TRow>(IQueryable<TRow> rows, string status, DateTime finishedBeforeUtc)
        where TRow : MessageRow =>
        rows.Where(row => row.Status == status && row.LastTryAtUtc < finishedBeforeUtc).OrderBy(static row => row.LastTryAtUtc);

    private static IQueryable<TRow> WithNoTry<TRow>(IQueryable<TRow> rows, string status, DateTime finishedBeforeUtc)
        where TRow : MessageRow =>
        rows.Where(row => row.Status == status && row.LastTryAtUtc == null && row.CreatedAtUtc < finishedBeforeUtc)
            .OrderBy(static row => row.LastTryAtUtc).ThenBy(static row => row.CreatedAtUtc);

    /// <summary>
    /// Deletes the rows of one range with statements of at most <see cref="_purgeChunkSize"/> rows, until a statement deletes
    /// fewer rows than its count or the range deleted <paramref name="rest"/> rows.
    /// </summary>
    private static async Task<int> DeleteInChunksAsync<TRow>(IQueryable<TRow> range, int rest, CancellationToken ct)
    {
        var deleted = 0;
        while (deleted < rest)
        {
            var count = Math.Min(_purgeChunkSize, rest - deleted);
            var chunk = await range.Take(count).ExecuteDeleteAsync(ct);
            deleted += chunk;
            if (chunk < count)
            {
                break;
            }
        }

        return deleted;
    }

    private static async Task SetAsideAsync<TRow>(IQueryable<TRow> rows, long sequence, Failure error, CancellationToken ct)
        where TRow : MessageRow
    {
        if (error.Type.IsTransient)
        {
            return;
        }

        var lastError = $"{error.Type.Name}: {error.Message}";
        await rows.Where(row => row.Sequence == sequence).ExecuteUpdateAsync(
            set => set
                .SetProperty(static row => row.Status, _failed)
                .SetProperty(static row => row.LeaseUntilUtc, (DateTime?)null)
                .SetProperty(static row => row.LastError, lastError),
            ct);
    }
}
