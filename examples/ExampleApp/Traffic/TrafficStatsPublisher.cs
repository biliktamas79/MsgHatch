using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.SignalR;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions;

namespace ExampleApp.Traffic;

/// <summary>
/// Sends the live traffic second by second (D338). Each second it closes the seconds that no count can reach any more,
/// keeps them for each tenant for <see cref="TrafficStatsOptions.HistorySeconds"/>, and sends each closed second to the
/// scopes with a watcher on <see cref="TrafficHub"/>: the whole tenant to the group of the tenant, and the outgoing rows of
/// a company to the group of that company. A page groups the seconds into bars of its own interval, so no second is
/// lost and no bar has a gap. <see cref="Watch"/> gives the kept seconds, so a new or reconnected page has its history.
/// </summary>
/// <param name="counter">The traffic counter.</param>
/// <param name="hub">The context of the traffic hub.</param>
/// <param name="scopes">The DI scopes of the recipient directory.</param>
/// <param name="options">The settings, with the kept history.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
public sealed class TrafficStatsPublisher(
    TrafficCounter counter,
    IHubContext<TrafficHub> hub,
    IServiceScopeFactory scopes,
    IOptions<TrafficStatsOptions> options,
    TimeProvider time,
    ILogger<TrafficStatsPublisher> logger) : BackgroundService
{
    /// <summary>
    /// The age in seconds at which the publisher closes a second. An add of a second runs during that second, so no add
    /// of it runs once the second after it ended.
    /// </summary>
    public const int CloseDelaySeconds = 2;

    private readonly Lock _lock = new();
    private readonly Dictionary<TenantKey, TenantHistory> _tenants = [];
    private readonly Dictionary<(TenantKey Tenant, string? Company), int> _watchers = [];

    // ponytail: the company of each user stays in memory for the life of the process; drop the entry when a user changes its company if that matters
    private readonly ConcurrentDictionary<(TenantKey Tenant, string User), string?> _userCompanies = new();
    private long? _lastClosed;

    /// <summary>The closed seconds that the publisher keeps for each tenant.</summary>
    public int HistorySeconds => options.Value.HistorySeconds;

    /// <summary>Gives the tenants and their companies that the publisher saw or that a caller watched.</summary>
    /// <returns>The tenant of each scope, with its companies.</returns>
    public IReadOnlyList<(string? Tenant, IReadOnlyList<string> Companies)> KnownScopes()
    {
        lock (_lock)
        {
            return [.. _tenants.Select(static pair => (pair.Key.Tenant?.Value, (IReadOnlyList<string>)[.. pair.Value.Companies.Order(StringComparer.Ordinal)]))];
        }
    }

    /// <summary>Adds a tenant, and a company of it, to the known scopes.</summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="company">The company, or null.</param>
    public void Track(TenantKey tenant, string? company)
    {
        lock (_lock)
        {
            HistoryOf(tenant).Add(company);
        }
    }

    /// <summary>Adds a watcher of a scope, and gives the kept seconds of the scope.</summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="company">The company, or null for the whole tenant.</param>
    /// <returns>The kept seconds of the scope, oldest first.</returns>
    public IReadOnlyList<TrafficSecond> Watch(TenantKey tenant, string? company)
    {
        lock (_lock)
        {
            _watchers[(tenant, company)] = _watchers.GetValueOrDefault((tenant, company)) + 1;
            var history = HistoryOf(tenant).Add(company);
            return [.. history.Seconds.Select(second => ScopeSecond(tenant, company, second))];
        }
    }

    /// <summary>Removes a watcher of a scope, for example after a change of the scope or a disconnect.</summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="company">The company, or null for the whole tenant.</param>
    public void Unwatch(TenantKey tenant, string? company)
    {
        lock (_lock)
        {
            var count = _watchers.GetValueOrDefault((tenant, company));
            if (count <= 1)
            {
                _watchers.Remove((tenant, company));
            }
            else
            {
                _watchers[(tenant, company)] = count - 1;
            }
        }
    }

    /// <summary>
    /// Closes each second that no count can reach any more, and sends it to the watched scopes. The timer of the service
    /// calls it each second, and a test calls it after it moves the fake clock.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when each closed second is sent.</returns>
    public async Task TickAsync(CancellationToken ct)
    {
        var lastClosable = time.GetUtcNow().ToUnixTimeSeconds() - CloseDelaySeconds;
        var oldestInBuckets = lastClosable - (TrafficCounter.BucketCount - CloseDelaySeconds) + 1;
        for (var second = Math.Max((_lastClosed ?? lastClosable - 1) + 1, oldestInBuckets); second <= lastClosable; second++)
        {
            await CloseAsync(second, counter.Take(second), ct);
            _lastClosed = second;
        }
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.TrafficStatsStarted(HistorySeconds);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await TickAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task CloseAsync(long second, TrafficSnapshot snapshot, CancellationToken ct)
    {
        var secondUtc = DateTime.UnixEpoch.AddSeconds(second);
        var tries = await TriesWithCompanyAsync(snapshot, ct);
        List<(TenantKey Tenant, string? Company, TenantSecond Second)> sends = [];
        lock (_lock)
        {
            foreach (var tenant in snapshot.Received.Select(static count => count.Key.Tenant).Concat(snapshot.Tries.Select(static count => count.Key.Tenant)).Distinct())
            {
                HistoryOf(tenant);
            }

            foreach (var (tenant, history) in _tenants)
            {
                var closed = new TenantSecond(secondUtc, ReceivedOf(snapshot, tenant), [.. tries.Where(row => row.Tenant == tenant).Select(static row => row.Row)]);
                history.Keep(closed, HistorySeconds);
                sends.AddRange(_watchers.Keys.Where(scope => scope.Tenant == tenant).Select(scope => (scope.Tenant, scope.Company, closed)));
            }
        }

        foreach (var (tenant, company, closed) in sends)
        {
            await SendAsync(tenant, company, ScopeSecond(tenant, company, closed), ct);
        }
    }

    private async Task SendAsync(TenantKey tenant, string? company, TrafficSecond second, CancellationToken ct)
    {
        var group = company is null ? SignalRGroups.ForTenant(tenant.Tenant) : SignalRGroups.ForCompany(tenant.Tenant, new CompanyId(company));
        try
        {
            await hub.Clients.Group(group).SendAsync(TrafficNames.SecondMethod, second, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.TrafficSecondSendFailed(second.Tenant, company, exception);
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

    private static TrafficSecond ScopeSecond(TenantKey tenant, string? company, TenantSecond second) =>
        new(tenant.Tenant?.Value, company, second.SecondUtc, company is null ? second.Received : [],
            OutgoingOf(company is null ? second.Tries : second.Tries.Where(row => row.Company == company)));

    private static ReceivedTraffic[] ReceivedOf(TrafficSnapshot snapshot, TenantKey tenant) =>
    [
        .. snapshot.Received
            .Where(count => count.Key.Tenant == tenant)
            .GroupBy(static count => (count.Key.MessageType, count.Key.Test))
            .Select(static group => new ReceivedTraffic(
                group.Key.MessageType, group.Key.Test, group.Sum(static count => count.Processed), group.Sum(static count => count.FailedTries)))
            .OrderBy(static row => row.MessageType, StringComparer.Ordinal).ThenBy(static row => row.Test),
    ];

    private static List<OutgoingTraffic> OutgoingOf(IEnumerable<CompanyTries> tries) =>
    [
        .. tries
            .GroupBy(static row => (row.MessageType, row.Channel, row.Outcome, row.Test))
            .Select(static group => new OutgoingTraffic(group.Key.MessageType, group.Key.Channel, group.Key.Outcome.ToString(), group.Key.Test, group.Sum(static row => row.Tries)))
            .OrderBy(static row => row.MessageType, StringComparer.Ordinal)
            .ThenBy(static row => row.Channel, StringComparer.Ordinal)
            .ThenBy(static row => row.Outcome, StringComparer.Ordinal)
            .ThenBy(static row => row.Test),
    ];

    private async Task<List<(TenantKey Tenant, CompanyTries Row)>> TriesWithCompanyAsync(TrafficSnapshot snapshot, CancellationToken ct)
    {
        List<(TenantKey Tenant, CompanyTries Row)> rows = [];
        foreach (var (key, count) in snapshot.Tries)
        {
            var company = await CompanyOfAsync(key.Tenant, key.Target, ct);
            rows.Add((key.Tenant, new CompanyTries(company, key.MessageType, key.Channel, key.Outcome, key.Test, count)));
        }

        return rows;
    }

    private async ValueTask<string?> CompanyOfAsync(TenantKey tenant, DeliveryTarget target, CancellationToken ct) => target.Kind switch
    {
        DeliveryTargetKind.Company => target.Id,
        DeliveryTargetKind.User => await UserCompanyAsync(tenant, target.Id, ct),
        _ => null,
    };

    private async ValueTask<string?> UserCompanyAsync(TenantKey tenant, string user, CancellationToken ct)
    {
        if (_userCompanies.TryGetValue((tenant, user), out var known))
        {
            return known;
        }

        var id = UserId.Create(user);
        if (id.IsError)
        {
            return null;
        }

        await using var scope = scopes.CreateAsyncScope();
        var profiles = await scope.ServiceProvider.GetRequiredKeyedService<IRecipientDirectory>(tenant).GetUsersAsync([id.Value], ct);
        if (profiles.IsError)
        {
            logger.TrafficCompanyLookupFailed(tenant.Tenant?.Value, profiles.Error.Type.Name);
            return null;
        }

        var company = profiles.Value.Count > 0 ? profiles.Value[0].Company?.Value : null;
        _userCompanies[(tenant, user)] = company;
        return company;
    }

    /// <summary>The kept closed seconds of one tenant, and the companies that its traffic or its watchers named.</summary>
    private sealed class TenantHistory
    {
        private readonly Queue<TenantSecond> _seconds = new();

        public IEnumerable<TenantSecond> Seconds => _seconds;

        public HashSet<string> Companies { get; } = new(StringComparer.Ordinal);

        public TenantHistory Add(string? company)
        {
            if (company is not null)
            {
                Companies.Add(company);
            }

            return this;
        }

        public void Keep(TenantSecond second, int historySeconds)
        {
            _seconds.Enqueue(second);
            while (_seconds.Count > historySeconds)
            {
                _seconds.Dequeue();
            }

            Companies.UnionWith(second.Tries.Select(static row => row.Company).OfType<string>());
        }
    }

    /// <summary>
    /// One closed second of a tenant, with the company of each row of tries. The rows are structs in arrays, and an idle
    /// second holds the shared empty arrays, so a kept second costs little memory.
    /// </summary>
    private sealed record TenantSecond(DateTime SecondUtc, ReceivedTraffic[] Received, CompanyTries[] Tries);

    private readonly record struct CompanyTries(string? Company, string MessageType, string Channel, PublishOutcome Outcome, bool Test, long Tries);
}
