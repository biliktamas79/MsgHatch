using ExampleApp.Notices;
using ExampleApp.PasswordResets;
using ExampleApp.Recipients;
using ExampleApp.Startup;
using Microsoft.Extensions.Options;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Pipeline;
using MsgHatch.Subscriptions.Management;

namespace ExampleApp.Traffic;

/// <summary>
/// Sends simulated domain events to the inbox at the rate and with the mix of its options (D340). At its start, it
/// writes the scenario "Acme and Globex" into each of its tenants that has no user, so the events reach the
/// subscriptions of that tenant. A company id is unique only inside its tenant, so Acme of <c>north</c> and Acme of
/// <c>south</c> are two companies.
/// </summary>
/// <param name="scopes">The DI scope of each event.</param>
/// <param name="options">The settings.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
public sealed class TrafficSimulator(
    IServiceScopeFactory scopes, IOptions<TrafficSimulatorOptions> options, TimeProvider time, ILogger<TrafficSimulator> logger)
    : BackgroundService
{
    private static readonly TimeSpan _tick = TimeSpan.FromMilliseconds(100);
    private readonly Random _random = new();
    private DateTimeOffset _lastTick = time.GetUtcNow();
    private long _dueMilliEvents;
    private long _sent;
    private double _eventsPerSecond = options.Value.EventsPerSecond;

    /// <summary>True when the options turn the simulator on.</summary>
    public bool Enabled => options.Value.Enabled;

    /// <summary>
    /// The simulated events of each second for all tenants. It starts at <see cref="TrafficSimulatorOptions.EventsPerSecond"/>,
    /// and the next tick uses a new rate. <see cref="TrafficSimulatorHub"/> checks the rate before it sets it.
    /// </summary>
    public double EventsPerSecond
    {
        get => Volatile.Read(ref _eventsPerSecond);
        set => Volatile.Write(ref _eventsPerSecond, value);
    }

    /// <summary>The message types of the simulated events.</summary>
    public static IReadOnlyList<string> MessageTypes { get; } = ["A", "B", "C", "D", "E", "F"];

    /// <summary>Selects a message type from the weights: each type gets the part of the range 0 to 1 of its weight.</summary>
    /// <param name="weights">The weight of each type.</param>
    /// <param name="roll">A random number from 0, included, to 1, not included.</param>
    /// <returns>The message type.</returns>
    public static string PickType(IReadOnlyDictionary<string, int> weights, double roll)
    {
        ArgumentNullException.ThrowIfNull(weights);
        var ordered = weights.Where(static pair => pair.Value > 0).OrderBy(static pair => pair.Key, StringComparer.Ordinal).ToArray();
        var point = roll * ordered.Sum(static pair => pair.Value);
        foreach (var (type, weight) in ordered)
        {
            if (point < weight)
            {
                return type;
            }

            point -= weight;
        }

        return ordered[^1].Key;
    }

    /// <summary>Writes the scenario into each tenant that has no user yet.</summary>
    /// <param name="tenants">The tenants.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when each tenant has the scenario.</returns>
    public async Task SeedTenantsAsync(IReadOnlyList<string> tenants, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tenants);
        foreach (var tenant in tenants)
        {
            await using var scope = scopes.CreateAsyncScope();
            var key = TenantKey.For(new TenantId(tenant));
            var directory = ActivatorUtilities.CreateInstance<ExampleRecipientDirectory>(scope.ServiceProvider, key);
            var hasUsers = await directory.HasUsersAsync(ct);
            if (hasUsers.IsFailure)
            {
                throw new InvalidOperationException($"The simulator could not read the users of {tenant}: {hasUsers.Failure.Type.Name}");
            }

            if (!hasUsers.Value)
            {
                await ExampleStartup.SeedAsync(directory, scope.ServiceProvider.GetRequiredKeyedService<ISubscriptionCommands>(key), ct);
            }
        }
    }

    /// <summary>
    /// Sends the events that are due since the last tick, from the rate and the time that passed. The timer of the service
    /// calls it every 100 ms, and a test calls it after it moves the fake clock.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the inbox has each event of the tick.</returns>
    public async Task TickAsync(CancellationToken ct)
    {
        var settings = options.Value;
        var now = time.GetUtcNow();
        _dueMilliEvents += (long)Math.Round(EventsPerSecond * (now - _lastTick).TotalMilliseconds);
        _lastTick = now;
        var count = _dueMilliEvents / 1000;
        _dueMilliEvents %= 1000;
        for (var index = 0; index < count; index++)
        {
            await AcceptOneAsync(settings, ct);
        }
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            return;
        }

        await SeedTenantsAsync(settings.EffectiveTenants, stoppingToken);
        logger.TrafficSimulatorStarted(settings.EventsPerSecond, string.Join(", ", settings.EffectiveTenants));
        _lastTick = time.GetUtcNow();
        using var timer = new PeriodicTimer(_tick, time);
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

    private async Task AcceptOneAsync(TrafficSimulatorOptions settings, CancellationToken ct)
    {
        var tenants = settings.EffectiveTenants;
        var tenant = tenants[_random.Next(tenants.Count)];
        var type = PickType(settings.Weights, _random.NextDouble());
        var flags = _random.Next(100) < settings.TestShare ? MessageFlags.Test : MessageFlags.None;
        var context = new MessageContext(Guid.NewGuid(), new TenantId(tenant), flags);
        await using var scope = scopes.CreateAsyncScope();
        var accepted = await AcceptAsync(scope.ServiceProvider.GetRequiredService<INotificationService>(), type, context, ct);
        if (accepted.IsFailure)
        {
            logger.SimulatedEventFailed(tenant, type, accepted.Failure.Type.Name);
        }
    }

    private ValueTask<FailureOr<Guid>> AcceptAsync(INotificationService service, string type, MessageContext context, CancellationToken ct)
    {
        var text = $"Simulated traffic {Interlocked.Increment(ref _sent)}";
        var (users, company) = ScopeOfANotice();
        return type switch
        {
            "A" => service.AcceptAsync(new EventA(users, company, text), context, ct),
            "B" => service.AcceptAsync(new EventB(users, company, text), context, ct),
            "C" => service.AcceptAsync(new EventC(users, company, text), context, ct),
            "D" => service.AcceptAsync(new EventD(users, company, text), context, ct),
            "E" => service.AcceptAsync(new EventE(users, company, text), context, ct),
            _ => service.AcceptAsync(APasswordReset(), context, ct),
        };
    }

    private (IReadOnlyList<int>? Users, int? Company) ScopeOfANotice()
    {
        if (_random.Next(2) == 0)
        {
            return (null, ExampleScenario.Companies[_random.Next(ExampleScenario.Companies.Count)].Id);
        }

        var first = ExampleScenario.Users[_random.Next(ExampleScenario.Users.Count)].Id;
        var second = ExampleScenario.Users[_random.Next(ExampleScenario.Users.Count)].Id;
        return ([.. new[] { first, second }.Distinct()], null);
    }

    private PasswordReset APasswordReset()
    {
        ExampleUser[] withEmail = [.. ExampleScenario.Users.Where(static user => user.Email is not null)];
        var user = withEmail[_random.Next(withEmail.Length)];
        return new PasswordReset(user.Id, user.Email!, user.UiLanguage);
    }
}
