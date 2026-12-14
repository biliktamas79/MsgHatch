using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The live traffic of the process, second by second (D343, D344). Each tick closes the seconds that no count can reach
/// any more, keeps them for each tenant for <see cref="TrafficOptions.HistorySeconds"/>, and writes each closed second to
/// the bounded channel of each watch of its tenant. A watch first gets the kept seconds of its scope, so a new or
/// reconnected chart has its history, and a slow watch drops its oldest second, so it never holds the monitor. Only the
/// traffic adds a tenant or a company, so a watch with other ids keeps nothing (D385). A watch of a tenant with no traffic
/// gets an empty second for each closed second.
/// </summary>
internal sealed class TrafficMonitor(
    TrafficCounter counter,
    ITrafficScopeResolver resolver,
    IOptions<TrafficOptions> options,
    TimeProvider time,
    ILogger<TrafficMonitor> logger) : ITrafficMonitor, ITrafficQueries
{
    /// <summary>
    /// The age in seconds at which the monitor closes a second. A count of a second runs during that second, so no count
    /// of it runs once the second after it ended.
    /// </summary>
    public const int CloseDelaySeconds = 2;

    /// <summary>The closed seconds that a watch holds for a slow reader before it drops its oldest second.</summary>
    public const int WatchBufferSeconds = 60;

    private readonly Lock _lock = new();
    private readonly Dictionary<TenantKey, TenantHistory> _tenants = [];
    private readonly List<Watcher> _watchers = [];

    /// <summary>The tenants whose last resolver call threw. Only the loop of <see cref="RunAsync"/> reads and changes it.</summary>
    private readonly HashSet<TenantKey> _failedResolverTenants = [];
    private long? _lastClosed;

    public async ValueTask RunAsync(CancellationToken ct)
    {
        logger.TrafficMonitorStarted(options.Value.HistorySeconds);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), time);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                await CloseDueSecondsAsync(ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }

    public ValueTask<FailureOr<IReadOnlyList<TrafficScope>>> GetScopesAsync(CancellationToken ct)
    {
        lock (_lock)
        {
            IReadOnlyList<TrafficScope> scopes =
            [
                .. _tenants
                    .OrderBy(static pair => pair.Key.Tenant is null)
                    .ThenBy(static pair => pair.Key.Tenant?.Value, StringComparer.Ordinal)
                    .Select(static pair => new TrafficScope
                    {
                        Tenant = pair.Key.Tenant?.Value,
                        CanWatchTenant = true,
                        Companies = [.. pair.Value.Companies.Order(StringComparer.Ordinal)],
                    }),
            ];
            return ValueTask.FromResult<FailureOr<IReadOnlyList<TrafficScope>>>(FailureOr<IReadOnlyList<TrafficScope>>.ForValue(scopes));
        }
    }

    public async IAsyncEnumerable<FailureOr<TrafficSecond>> WatchAsync(
        string? tenant, string? company, [EnumeratorCancellation] CancellationToken ct)
    {
        if (TrafficRules.CheckScope(tenant, company) is { } error)
        {
            yield return error;
            yield break;
        }

        var watcher = new Watcher(TenantKey.For(tenant is null ? null : new TenantId(tenant)), company);
        List<TrafficSecond> backfill;
        lock (_lock)
        {
            backfill = _tenants.TryGetValue(watcher.Tenant, out var history)
                ? [.. history.Seconds.Select(second => ScopeSecond(watcher.Tenant, company, second))]
                : [];
            _watchers.Add(watcher);
        }

        try
        {
            foreach (var second in backfill)
            {
                yield return second;
            }

            while (await NextOrNullAtCancelAsync(watcher.Seconds.Reader, ct) is { } next)
            {
                yield return next;
            }
        }
        finally
        {
            lock (_lock)
            {
                _watchers.Remove(watcher);
            }
        }
    }

    private static async ValueTask<TrafficSecond?> NextOrNullAtCancelAsync(ChannelReader<TrafficSecond> reader, CancellationToken ct)
    {
        try
        {
            return await reader.ReadAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>
    /// Closes each second that no count can reach any more. After a stall, it closes only the seconds that the buckets
    /// still hold.
    /// </summary>
    // ponytail: after a stall of more than 14 s, a reused bucket holds the counts of two seconds; a stall that long is a failure of the host
    private async Task CloseDueSecondsAsync(CancellationToken ct)
    {
        var lastClosable = time.GetUtcNow().ToUnixTimeSeconds() - CloseDelaySeconds;
        var oldestInBuckets = lastClosable - (TrafficCounter.BucketCount - CloseDelaySeconds) + 1;
        var first = _lastClosed is { } lastClosed ? Math.Max(lastClosed + 1, oldestInBuckets) : FirstWithCounts(oldestInBuckets, lastClosable);
        for (var second = first; second <= lastClosable; second++)
        {
            await CloseAsync(second, counter.Take(second), ct);
            _lastClosed = second;
        }
    }

    /// <summary>
    /// Gives the first second of the first tick: the oldest second whose bucket holds counts, or else the last second that
    /// the tick can close. So a count from before the start of the monitor gets its own second, and does not show 16
    /// seconds later in the second that reuses its bucket (B-6).
    /// </summary>
    private long FirstWithCounts(long oldestInBuckets, long lastClosable)
    {
        for (var second = oldestInBuckets; second < lastClosable; second++)
        {
            if (counter.HasCounts(second))
            {
                return second;
            }
        }

        return lastClosable;
    }

    private async Task CloseAsync(long second, TrafficSnapshot snapshot, CancellationToken ct)
    {
        var secondUtc = DateTime.UnixEpoch.AddSeconds(second);
        var tries = await TriesWithCompanyAsync(snapshot, ct);
        lock (_lock)
        {
            foreach (var tenant in snapshot.Received.Select(static count => count.Key.Tenant).Concat(tries.Select(static row => row.Tenant)))
            {
                HistoryOf(tenant);
            }

            foreach (var (tenant, history) in _tenants)
            {
                var closed = new TenantSecond(secondUtc, ReceivedOf(snapshot, tenant), [.. tries.Where(row => row.Tenant == tenant).Select(static row => row.Row)]);
                history.Keep(closed, options.Value.HistorySeconds);
                var watched = false;
                foreach (var watcher in _watchers.Where(watcher => watcher.Tenant == tenant))
                {
                    watcher.Seconds.Writer.TryWrite(ScopeSecond(tenant, watcher.Company, closed));
                    watched = true;
                }

                DropWhenIdle(tenant, history, watched);
            }

            var empty = new TenantSecond(secondUtc, [], []);
            foreach (var watcher in _watchers.Where(watcher => !_tenants.ContainsKey(watcher.Tenant)))
            {
                watcher.Seconds.Writer.TryWrite(ScopeSecond(watcher.Tenant, watcher.Company, empty));
            }
        }
    }

    /// <summary>
    /// Drops the history of a tenant with no traffic in its kept seconds and no watcher, so an idle tenant keeps no memory
    /// (B-2). Its next traffic adds it again. A remove during the enumeration of a dictionary is allowed since .NET Core 3.0.
    /// </summary>
    private void DropWhenIdle(TenantKey tenant, TenantHistory history, bool watched)
    {
        if (!history.HasTraffic && !watched)
        {
            _tenants.Remove(tenant);
        }
    }

    private TenantHistory HistoryOf(TenantKey tenant)
    {
        if (!_tenants.TryGetValue(tenant, out var history))
        {
            history = new TenantHistory();
            _tenants.Add(tenant, history);
        }

        return history;
    }

    /// <summary>
    /// Asks the resolver one time for each tenant of the second, and merges the rows of the tenant by company, message type,
    /// channel, outcome, and test flag, with the sum of the tries (D555).
    /// </summary>
    private async Task<List<(TenantKey Tenant, CompanyTries Row)>> TriesWithCompanyAsync(TrafficSnapshot snapshot, CancellationToken ct)
    {
        List<(TenantKey Tenant, CompanyTries Row)> rows = [];
        foreach (var ofTenant in snapshot.Tries.GroupBy(static count => count.Key.Tenant))
        {
            TriesCount[] counts = [.. ofTenant];
            DeliveryTarget[] targets = [.. counts.Select(static count => count.Key.Target)];
            rows.AddRange(MergedRows(ofTenant.Key, counts, await CompaniesOfAsync(ofTenant.Key, targets, ct)));
        }

        return rows;
    }

    /// <summary>
    /// Gives the company of each target, or null, so each try of the tenant counts with no company. A result with another
    /// count than the targets logs the Warning 3406. A resolver of a host that throws logs the Warning 3407 only for the
    /// first failure of the tenant after a success or after the start (D573). A cancel of <paramref name="ct"/> ends the
    /// monitor.
    /// </summary>
    private async Task<IReadOnlyList<string?>?> CompaniesOfAsync(TenantKey tenant, DeliveryTarget[] targets, CancellationToken ct)
    {
        var resolved = await Boundary.RunAsync(
            static async call => FailureOr<IReadOnlyList<string?>>.ForValue(await call.Resolver.CompaniesOfAsync(call.Tenant, call.Targets, call.Ct)),
            (Resolver: resolver, Tenant: tenant, Targets: targets, Ct: ct),
            ct);
        if (resolved.IsFailure)
        {
            ct.ThrowIfCancellationRequested();
            if (_failedResolverTenants.Add(tenant))
            {
                logger.ScopeResolverFailed(tenant.Tenant?.Value, targets.Length, resolved.Failure.Message!);
            }

            return null;
        }

        _failedResolverTenants.Remove(tenant);
        var companies = resolved.Value;
        if (companies.Count == targets.Length)
        {
            return companies;
        }

        logger.ScopeResolverGaveAnotherCount(tenant.Tenant?.Value, companies.Count, targets.Length);
        return null;
    }

    private static IEnumerable<(TenantKey Tenant, CompanyTries Row)> MergedRows(TenantKey tenant, TriesCount[] counts, IReadOnlyList<string?>? companies) =>
        counts
            .Select((count, index) => (Company: companies?[index], count.Key, count.Tries))
            .GroupBy(static row => (row.Company, row.Key.MessageType, row.Key.Channel, row.Key.Outcome, row.Key.Test))
            .Select(group => (tenant, new CompanyTries(
                group.Key.Company, group.Key.MessageType, group.Key.Channel, group.Key.Outcome, group.Key.Test, group.Sum(static row => row.Tries))));

    private static TrafficSecond ScopeSecond(TenantKey tenant, string? company, TenantSecond second) =>
        new()
        {
            Tenant = tenant.Tenant?.Value,
            Company = company,
            SecondUtc = second.SecondUtc,
            Received = company is null ? second.Received : [],
            Outgoing = OutgoingOf(company is null ? second.Tries : second.Tries.Where(row => row.Company == company)),
        };

    private static ReceivedTraffic[] ReceivedOf(TrafficSnapshot snapshot, TenantKey tenant) =>
    [
        .. snapshot.Received
            .Where(count => count.Key.Tenant == tenant)
            .GroupBy(static count => (count.Key.MessageType, count.Key.Test))
            .Select(static group => new ReceivedTraffic
            {
                MessageType = group.Key.MessageType,
                Test = group.Key.Test,
                Processed = group.Sum(static count => count.Processed),
                FailedTries = group.Sum(static count => count.FailedTries),
            })
            .OrderBy(static row => row.MessageType, StringComparer.Ordinal).ThenBy(static row => row.Test),
    ];

    private static OutgoingTraffic[] OutgoingOf(IEnumerable<CompanyTries> tries) =>
    [
        .. tries
            .GroupBy(static row => (row.MessageType, row.Channel, row.Outcome, row.Test))
            .Select(static group => new OutgoingTraffic
            {
                MessageType = group.Key.MessageType,
                Channel = group.Key.Channel,
                Outcome = group.Key.Outcome,
                Test = group.Key.Test,
                Tries = group.Sum(static row => row.Tries),
            })
            .OrderBy(static row => row.MessageType, StringComparer.Ordinal)
            .ThenBy(static row => row.Channel, StringComparer.Ordinal)
            .ThenBy(static row => row.Outcome)
            .ThenBy(static row => row.Test),
    ];

    /// <summary>One watch: its scope, and the closed seconds that its reader did not read yet.</summary>
    private sealed class Watcher(TenantKey tenant, string? company)
    {
        public TenantKey Tenant { get; } = tenant;

        public string? Company { get; } = company;

        public Channel<TrafficSecond> Seconds { get; } = Channel.CreateBounded<TrafficSecond>(
            new BoundedChannelOptions(WatchBufferSeconds) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    }

    /// <summary>The kept closed seconds of one tenant, and the companies that its traffic named.</summary>
    private sealed class TenantHistory
    {
        private readonly Queue<TenantSecond> _seconds = new();
        private int _secondsWithTraffic;

        public IEnumerable<TenantSecond> Seconds => _seconds;

        public HashSet<string> Companies { get; } = new(StringComparer.Ordinal);

        /// <summary>True when a kept second has a row of traffic.</summary>
        public bool HasTraffic => _secondsWithTraffic > 0;

        public void Keep(TenantSecond second, int historySeconds)
        {
            _seconds.Enqueue(second);
            _secondsWithTraffic += second.HasRows ? 1 : 0;
            while (_seconds.Count > historySeconds)
            {
                _secondsWithTraffic -= _seconds.Dequeue().HasRows ? 1 : 0;
            }

            Companies.UnionWith(second.Tries.Select(static row => row.Company).OfType<string>());
        }
    }

    /// <summary>
    /// One closed second of a tenant, with the company of each row of tries. The rows are structs in arrays, and an idle
    /// second holds the shared empty arrays, so a kept second costs little memory.
    /// </summary>
    private sealed record TenantSecond(DateTime SecondUtc, ReceivedTraffic[] Received, CompanyTries[] Tries)
    {
        public bool HasRows => Received.Length + Tries.Length > 0;
    }

    private readonly record struct CompanyTries(string? Company, string MessageType, string Channel, PublishOutcome Outcome, bool Test, long Tries);
}
