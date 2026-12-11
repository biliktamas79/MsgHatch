using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.Tests.Unit.TestTypes;

/// <summary>
/// A container with <c>UseTrafficMonitoring</c>, the fake clock, and dispatch stores that accept each call, with the
/// monitor running. A test counts through the traffic wrappers, moves the clock one second at a time, and reads the
/// closed seconds of a watch.
/// </summary>
public sealed class TrafficMonitorHost : IAsyncDisposable
{
    /// <summary>The Unix second of <see cref="TestHost.Start"/>, the second of each count before a move of the clock.</summary>
    public static readonly long StartSecond = TestHost.Start.ToUnixTimeSeconds();

    private readonly ServiceProvider _provider;
    private readonly CancellationTokenSource _stop;
    private readonly Task _run;

    private TrafficMonitorHost(ServiceProvider provider, FakeTimeProvider time, bool runMonitor)
    {
        _provider = provider;
        Time = time;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _run = runMonitor ? provider.GetRequiredService<ITrafficMonitor>().RunAsync(_stop.Token).AsTask() : Task.CompletedTask;
    }

    public FakeTimeProvider Time { get; }

    public IServiceProvider Services => _provider;

    public IInboxDispatchStore Inbox => _provider.GetRequiredService<IInboxDispatchStore>();

    public IOutboxDispatchStore Outbox => _provider.GetRequiredService<IOutboxDispatchStore>();

    public ITrafficQueries Queries => _provider.GetRequiredService<ITrafficQueries>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Builds the container with the monitor, and starts the monitor, so its timer counts from <see cref="TestHost.Start"/>.
    /// With <paramref name="runMonitor"/> false, the monitor does not run, as in a host that never calls its <c>RunAsync</c>.
    /// </summary>
    public static TrafficMonitorHost Start(
        bool enableLogging = false,
        IReadOnlyDictionary<string, string?>? configuration = null,
        IOutboxDispatchStore? outbox = null,
        IInboxDispatchStore? inbox = null,
        Action<MsgHatchBuilder>? configure = null,
        bool runMonitor = true)
    {
        var time = TestHost.NewFakeTime();
        var services = TestHost.CreateServices(time, configuration);
        var builder = services.AddMsgHatch(o => o.EnableLogging = enableLogging)
            .UseTrafficMonitoring()
            .UseInboxDispatchStore(_ => inbox ?? new NoOpInboxDispatchStore())
            .UseOutboxDispatchStore(_ => outbox ?? new NoOpOutboxDispatchStore());
        configure?.Invoke(builder);
        return new TrafficMonitorHost(services.Build(), time, runMonitor);
    }

    public static DateTime SecondUtc(long secondsAfterStart) => DateTime.UnixEpoch.AddSeconds(StartSecond + secondsAfterStart);

    public async Task<Failure?> RecordTryAsync(OutgoingMessage message, PublishOutcome outcome = PublishOutcome.Succeeded) =>
        await Outbox.RecordTryAsync(message, TrafficMessages.ATry(message, outcome), nextTryAtUtc: null, Ct);

    public async Task<Failure?> CompleteAsync(ReceivedMessage message) =>
        await Inbox.CompleteAsync(message, Time.GetUtcNow().UtcDateTime, Ct);

    public async Task<Failure?> FailAsync(ReceivedMessage message) =>
        await Inbox.FailAsync(message, "boom", Time.GetUtcNow().UtcDateTime, nextTryAtUtc: null, Ct);

    public TrafficWatch Watch(string? tenant, string? company = null) => new(Queries, tenant, company);

    /// <summary>Moves the clock one second, and gives the second that the watch gets for it.</summary>
    public async Task<TrafficSecond> AdvanceAsync(TrafficWatch watch)
    {
        var next = watch.NextSecondAsync();
        Time.Advance(TimeSpan.FromSeconds(1));
        return await next;
    }

    /// <summary>Moves the clock one second at a time, and gives the seconds that the watch gets for the moves.</summary>
    public async Task<List<TrafficSecond>> AdvanceAsync(TrafficWatch watch, int seconds)
    {
        List<TrafficSecond> closed = [];
        for (var index = 0; index < seconds; index++)
        {
            closed.Add(await AdvanceAsync(watch));
        }

        return closed;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _run;
        _stop.Dispose();
        await _provider.DisposeAsync();
    }
}

/// <summary>
/// A watch of <see cref="ITrafficQueries"/> with a token of its own, which the hang guard of the tests cancels. A watch
/// starts at the first read, so a test reads before it moves the clock.
/// </summary>
public sealed class TrafficWatch : IAsyncDisposable
{
    private readonly CancellationTokenSource _hang;
    private readonly CancellationTokenSource _cancel;
    private readonly IAsyncEnumerator<FailureOr<TrafficSecond>> _items;
    private Task<bool>? _pending;

    public TrafficWatch(ITrafficQueries queries, string? tenant, string? company)
    {
        _hang = new CancellationTokenSource(TestHost.HangGuard, TimeProvider.System);
        _cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken, _hang.Token);
        _items = queries.WatchAsync(tenant, company, _cancel.Token).GetAsyncEnumerator(_cancel.Token);
    }

    /// <summary>Gives the next item, or null at the end of the stream.</summary>
    public async Task<FailureOr<TrafficSecond>?> NextAsync()
    {
        _pending = _items.MoveNextAsync().AsTask();
        return await _pending ? (FailureOr<TrafficSecond>?)_items.Current : null;
    }

    public async Task<TrafficSecond> NextSecondAsync() =>
        await NextAsync() is { IsFailure: false } item ? item.Value : throw new InvalidOperationException("The watch ended, or gave an error.");

    public async Task<List<TrafficSecond>> NextSecondsAsync(int count)
    {
        List<TrafficSecond> seconds = [];
        for (var index = 0; index < count; index++)
        {
            seconds.Add(await NextSecondAsync());
        }

        return seconds;
    }

    public Task CancelAsync() => _cancel.CancelAsync();

    /// <summary>Cancels the watch, waits for a read that is still open, and ends the stream.</summary>
    public async ValueTask DisposeAsync()
    {
        await _cancel.CancelAsync();
        if (_pending is not null)
        {
            await _pending;
        }

        await _items.DisposeAsync();
        _cancel.Dispose();
        _hang.Dispose();
    }
}
