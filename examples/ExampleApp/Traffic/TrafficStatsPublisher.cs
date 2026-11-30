using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using MsgHatch.Channels.SignalR;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions;

namespace ExampleApp.Traffic;

/// <summary>
/// Sends the live traffic (D338). Each second it takes the counts of <see cref="TrafficCounter"/> into a ring of the last
/// 10 seconds. When the interval of a tenant ends, it sends the window of the tenant to the group of the tenant, and the
/// outgoing rows of each company to the group of that company, on <see cref="TrafficHub"/>. It also sends an empty window
/// to each tenant and company that it saw since the start, so a page shows zero.
/// </summary>
/// <param name="counter">The traffic counter.</param>
/// <param name="hub">The context of the traffic hub.</param>
/// <param name="scopes">The DI scopes of the recipient directory.</param>
/// <param name="options">The settings, with the default interval.</param>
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
    private const int _ringSeconds = TrafficNames.MaxIntervalSeconds;
    private readonly Lock _lock = new();
    private readonly Queue<TrafficBucket> _ring = new();
    private readonly Dictionary<TenantKey, TenantWindow> _tenants = [];

    // ponytail: the company of each user stays in memory for the life of the process; drop the entry when a user changes its company if that matters
    private readonly ConcurrentDictionary<(TenantKey Tenant, string User), string?> _userCompanies = new();

    /// <summary>Gives the tenants and their companies that the publisher saw or that a caller watched.</summary>
    /// <returns>The tenant of each scope, with its companies.</returns>
    public IReadOnlyList<(string? Tenant, IReadOnlyList<string> Companies)> KnownScopes()
    {
        lock (_lock)
        {
            return [.. _tenants.Select(static pair => (pair.Key.Tenant?.Value, (IReadOnlyList<string>)[.. pair.Value.Companies.Order(StringComparer.Ordinal)]))];
        }
    }

    /// <summary>Adds a tenant, and a company of it, to the scopes that get a window.</summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="company">The company, or null.</param>
    public void Track(TenantKey tenant, string? company)
    {
        lock (_lock)
        {
            var window = WindowOf(tenant);
            if (company is not null)
            {
                window.Companies.Add(company);
            }
        }
    }

    /// <summary>Gives the interval of a tenant.</summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The interval in seconds.</returns>
    public int IntervalOf(TenantKey tenant)
    {
        lock (_lock)
        {
            return _tenants.TryGetValue(tenant, out var window) ? window.Seconds : options.Value.DefaultIntervalSeconds;
        }
    }

    /// <summary>Sets the interval of a tenant. The next window of the tenant ends after the new interval.</summary>
    /// <param name="tenant">The tenant.</param>
    /// <param name="seconds">The interval in seconds, 1 to 10.</param>
    public void SetInterval(TenantKey tenant, int seconds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(seconds, TrafficNames.MinIntervalSeconds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(seconds, TrafficNames.MaxIntervalSeconds);
        lock (_lock)
        {
            var window = WindowOf(tenant);
            window.Seconds = seconds;
            window.SecondsLeft = seconds;
        }

        logger.TrafficIntervalChanged(tenant.Tenant?.Value, seconds);
    }

    /// <summary>
    /// Takes the counts of the last second, and sends each window that ends now. The timer of the service calls it each
    /// second, and a test calls it after it moves the fake clock.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when each window is sent.</returns>
    public async Task TickAsync(CancellationToken ct)
    {
        var endUtc = time.GetUtcNow().UtcDateTime;
        List<DueWindow> due;
        lock (_lock)
        {
            due = DueWindows(counter.Take());
        }

        foreach (var window in due)
        {
            await SendAsync(window, endUtc, ct);
        }
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.TrafficStatsStarted(options.Value.DefaultIntervalSeconds);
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

    private List<DueWindow> DueWindows(TrafficBucket bucket)
    {
        _ring.Enqueue(bucket);
        while (_ring.Count > _ringSeconds)
        {
            _ring.Dequeue();
        }

        foreach (var tenant in TenantsOf(bucket))
        {
            WindowOf(tenant);
        }

        List<DueWindow> due = [];
        foreach (var (tenant, window) in _tenants)
        {
            if (--window.SecondsLeft > 0)
            {
                continue;
            }

            window.SecondsLeft = window.Seconds;
            due.Add(new DueWindow(tenant, window.Seconds, [.. _ring.TakeLast(window.Seconds)], [.. window.Companies]));
        }

        return due;
    }

    private static IEnumerable<TenantKey> TenantsOf(TrafficBucket bucket) =>
        bucket.Received.Select(static pair => pair.Key.Tenant).Concat(bucket.Tries.Select(static pair => pair.Key.Tenant)).Distinct();

    private TenantWindow WindowOf(TenantKey tenant)
    {
        if (!_tenants.TryGetValue(tenant, out var window))
        {
            var seconds = options.Value.DefaultIntervalSeconds;
            window = new TenantWindow { Seconds = seconds, SecondsLeft = seconds };
            _tenants.Add(tenant, window);
        }

        return window;
    }

    private async Task SendAsync(DueWindow window, DateTime endUtc, CancellationToken ct)
    {
        var tenant = window.Tenant.Tenant?.Value;
        var startUtc = endUtc.AddSeconds(-window.Seconds);
        var tries = await TriesWithCompanyAsync(window, ct);
        var tenantStats = new TrafficStats(tenant, Company: null, startUtc, endUtc, window.Seconds, ReceivedOf(window), OutgoingOf(tries));
        await SendAsync(SignalRGroups.ForTenant(window.Tenant.Tenant), tenantStats, ct);
        foreach (var company in CompaniesOf(window, tries))
        {
            var companyStats = tenantStats with { Company = company, Received = [], Outgoing = OutgoingOf(tries.Where(row => row.Company == company)) };
            await SendAsync(SignalRGroups.ForCompany(window.Tenant.Tenant, new CompanyId(company)), companyStats, ct);
        }
    }

    private async Task SendAsync(string group, TrafficStats stats, CancellationToken ct)
    {
        try
        {
            await hub.Clients.Group(group).SendAsync(TrafficNames.StatsMethod, stats, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.TrafficWindowSendFailed(stats.Tenant, stats.Company, exception);
        }
    }

    private SortedSet<string> CompaniesOf(DueWindow window, List<(string? Company, TryKey Key, long Tries)> tries)
    {
        var companies = new SortedSet<string>(window.Companies, StringComparer.Ordinal);
        foreach (var company in tries.Select(static row => row.Company).OfType<string>())
        {
            companies.Add(company);
        }

        lock (_lock)
        {
            WindowOf(window.Tenant).Companies.UnionWith(companies);
        }

        return companies;
    }

    private static List<ReceivedTraffic> ReceivedOf(DueWindow window) =>
    [
        .. window.Buckets
            .SelectMany(static bucket => bucket.Received)
            .Where(pair => pair.Key.Tenant == window.Tenant)
            .GroupBy(static pair => (pair.Key.MessageType, pair.Key.Test))
            .Select(static group => new ReceivedTraffic(
                group.Key.MessageType, group.Key.Test, group.Sum(static pair => pair.Value.Processed), group.Sum(static pair => pair.Value.FailedTries)))
            .OrderBy(static row => row.MessageType, StringComparer.Ordinal).ThenBy(static row => row.Test),
    ];

    private static List<OutgoingTraffic> OutgoingOf(IEnumerable<(string? Company, TryKey Key, long Tries)> tries) =>
    [
        .. tries
            .GroupBy(static row => (row.Key.MessageType, row.Key.Channel, row.Key.Outcome, row.Key.Test))
            .Select(static group => new OutgoingTraffic(
                group.Key.MessageType, group.Key.Channel, group.Key.Outcome.ToString(), group.Key.Test, group.Sum(static row => row.Tries)))
            .OrderBy(static row => row.MessageType, StringComparer.Ordinal)
            .ThenBy(static row => row.Channel, StringComparer.Ordinal)
            .ThenBy(static row => row.Outcome, StringComparer.Ordinal)
            .ThenBy(static row => row.Test),
    ];

    private async Task<List<(string? Company, TryKey Key, long Tries)>> TriesWithCompanyAsync(DueWindow window, CancellationToken ct)
    {
        List<(string? Company, TryKey Key, long Tries)> rows = [];
        foreach (var (key, count) in window.Buckets.SelectMany(static bucket => bucket.Tries).Where(pair => pair.Key.Tenant == window.Tenant))
        {
            rows.Add((await CompanyOfAsync(key.Tenant, key.Target, ct), key, count.Value));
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

    private sealed class TenantWindow
    {
        public int Seconds { get; set; }

        public int SecondsLeft { get; set; }

        public HashSet<string> Companies { get; } = new(StringComparer.Ordinal);
    }

    private sealed record DueWindow(TenantKey Tenant, int Seconds, TrafficBucket[] Buckets, string[] Companies);
}
