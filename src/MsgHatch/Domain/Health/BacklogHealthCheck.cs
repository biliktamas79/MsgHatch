using System.Globalization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;

namespace MsgHatch.Domain.Health;

/// <summary>
/// The outbox backlog check (D430, D431, D434, D435): whether a due message of a channel waits longer than
/// <c>StuckAfter</c>. A refresh of <see cref="KeptRefresh{T}"/> makes one count of the pending messages of all tenants, and
/// groups the rows by channel. The age of a channel is the time of the count minus the earliest next try time of its
/// pending messages, or 0. A store error keeps the last counts, and does not change their status (D431).
/// </summary>
internal sealed class BacklogHealthCheck(IOutboxDispatchStore store, BacklogCheckOptions options, TimeProvider time) : IHealthCheck
{
    private static readonly TrafficQuery _pending = new() { Status = DeliveryStatus.Pending, IncludeTest = true };

    private readonly KeptRefresh<ChannelBacklog[]> _counts = new(
        ct => CountAsync(store, ct), options.CacheDuration, waitForEachRefresh: false, time);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var kept = await _counts.GetAsync().WaitAsync(cancellationToken);
        if (kept.ReadAtUtc is not { } countUtc)
        {
            return HealthCheckResult.Degraded(
                $"The backlog of the outbox is unknown. The outbox store failed with {kept.StoreError!.Name}.",
                data: new Dictionary<string, object> { ["state"] = "Unknown", ["storeError"] = kept.StoreError.Name });
        }

        var data = DataOf(kept.Value, countUtc);
        ChannelBacklog[] stuck = [.. kept.Value.Where(channel => channel.AgeAt(countUtc) > options.StuckAfter)];
        var description = stuck.Length == 0 ? PendingText(kept.Value, countUtc) : StuckText(stuck, countUtc);
        if (kept.StoreError is { } storeError)
        {
            var countText = countUtc.ToString("O", CultureInfo.InvariantCulture);
            description += $" The outbox store failed with {storeError.Name}, so these counts are from {countText}.";
            data["storeError"] = storeError.Name;
            data["countUtc"] = countText;
        }

        return new HealthCheckResult(stuck.Length == 0 ? HealthStatus.Healthy : HealthStatus.Degraded, description, data: data);
    }

    private static async ValueTask<FailureOr<ChannelBacklog[]>> CountAsync(IOutboxDispatchStore store, CancellationToken ct)
    {
        var rows = await store.CountAsync(_pending, ct);
        return rows.IsFailure ? rows.Failure : ChannelBacklog.Of(rows.Value);
    }

    private static Dictionary<string, object> DataOf(ChannelBacklog[] channels, DateTime countUtc)
    {
        var data = new Dictionary<string, object>();
        foreach (var channel in channels)
        {
            var topic = DispatchTopic.ForChannel(channel.Channel).Name;
            data[$"{topic}:pending"] = channel.Pending;
            data[$"{topic}:oldestDueSeconds"] = WholeSeconds(channel.AgeAt(countUtc));
        }

        return data;
    }

    private static string PendingText(ChannelBacklog[] channels, DateTime countUtc)
    {
        var pending = channels.Sum(static channel => channel.Pending);
        if (pending == 0)
        {
            return "No outgoing message is pending.";
        }

        var oldest = WholeSeconds(channels.Max(channel => channel.AgeAt(countUtc)));
        return pending == 1
            ? $"1 outgoing message is pending, and the oldest due message waits for {oldest} seconds."
            : $"{pending} outgoing messages are pending, and the oldest due message waits for {oldest} seconds.";
    }

    private string StuckText(ChannelBacklog[] stuck, DateTime countUtc) =>
        string.Join(' ', stuck.Select(channel =>
            $"The oldest due message of the channel {channel.Channel.Name} waits for {WholeSeconds(channel.AgeAt(countUtc))} seconds."))
        + $" StuckAfter is {WholeSeconds(options.StuckAfter)} seconds.";

    private static long WholeSeconds(TimeSpan age) => (long)age.TotalSeconds;

    /// <summary>The pending messages of one channel: their number, and the earliest next try time.</summary>
    internal sealed record ChannelBacklog(ChannelId Channel, int Pending, DateTime? OldestDueAtUtc)
    {
        public static ChannelBacklog[] Of(IReadOnlyList<MessageCount> rows) =>
        [
            .. rows.Where(static row => row.Channel is not null && row.Count > 0)
                .GroupBy(static row => row.Channel!.Value)
                .Select(static group => new ChannelBacklog(group.Key, group.Sum(static row => row.Count), group.Min(static row => row.OldestDueAtUtc)))
                .OrderBy(static channel => channel.Channel.Name, StringComparer.Ordinal),
        ];

        /// <summary>The age of the oldest due message at the time of the count, or 0 when no message is due.</summary>
        public TimeSpan AgeAt(DateTime countUtc) => OldestDueAtUtc is { } dueUtc && dueUtc < countUtc ? countUtc - dueUtc : TimeSpan.Zero;
    }
}
