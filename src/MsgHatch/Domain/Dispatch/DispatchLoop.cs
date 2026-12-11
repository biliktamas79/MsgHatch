using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// One dispatch loop (section 4.9): a claim loop writes the claimed messages into a bounded work queue, and the send
/// workers read it. The claim loop waits for the earliest of a signal of its topic, the next due time, a time that a
/// worker gives to it, and the poll delay (D102, D103). A claim round that throws, for example a health check of a
/// transport of the host, is logged, and the loop tries again after the poll delay (section 4.12). The loop keeps the time and
/// the error of its last claim for the health checks (D436), in volatile fields with no allocation. At the stop, it
/// releases each claimed message that no worker started at once, while the started messages end (D458, D464). A batch
/// starts no position whose lease ends within <see cref="DispatchOptions.LeaseSafetyMargin"/>, and releases it (D512).
/// </summary>
/// <typeparam name="T">The message type.</typeparam>
internal sealed class DispatchLoop<T>(
    IDispatchWork<T> work, DispatchOptions options, IDispatchSignal signal, TimeProvider time, ILogger logger)
    : IDispatchLoopState
    where T : class
{
    private const int _positionNotStarted = 0;
    private const int _positionStarted = 1;
    private const int _positionReleased = 2;

    private readonly Lock _gate = new();
    private DateTime? _givenAtUtc;
    private CancellationTokenSource? _wake;
    private DateTime? _wakeDueUtc;
    private volatile Channel<T>? _queue;
    private int _running;
    private long _lastClaimTicks;
    private volatile FailureType? _lastClaimError;

    private enum Wake
    {
        Due,
        Signal,
        TimeGiven,
    }

    /// <summary>The messages in the work queue of the running loop, for the gauge <c>msghatch.queue.length</c>.</summary>
    public int QueueLength => _queue?.Reader.Count ?? 0;

    public DispatchTopic Topic => work.Topic;

    public bool IsRunning => Volatile.Read(ref _running) == 1;

    public LastClaim LastClaim
    {
        get
        {
            var ticks = Volatile.Read(ref _lastClaimTicks);
            return new LastClaim(ticks == 0 ? null : new DateTime(ticks, DateTimeKind.Utc), _lastClaimError, work.Down);
        }
    }

    /// <summary>Runs the loop until the token is cancelled. A second call while the loop runs throws (D385).</summary>
    /// <exception cref="InvalidOperationException">The loop runs already.</exception>
    public async ValueTask RunAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            throw new InvalidOperationException(
                $"A dispatcher must run one RunAsync at a time (D385). The dispatch loop of the topic {work.Topic.Name} runs already.");
        }

        try
        {
            await RunQueueAsync(ct);
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    private async Task RunQueueAsync(CancellationToken ct)
    {
        var queue = Channel.CreateBounded<T>(new BoundedChannelOptions(options.QueueCapacity) { SingleWriter = true });
        _queue = queue;
        using var record = new RecordToken(time, ct);
        List<T> notStarted = [];
        Task[] workers =
            [.. Enumerable.Range(0, options.MaxDegreeOfParallelism).Select(_ => WorkAsync(queue.Reader, notStarted, record.Token, ct))];
        Task releaseOfTheQueue;
        try
        {
            await ClaimUntilCancelledAsync(queue, ct);
        }
        finally
        {
            queue.Writer.TryComplete();
            releaseOfTheQueue = ReleaseNotStartedAsync(TakeQueued(queue.Reader), record.Token).AsTask();
        }

        await Task.WhenAll(workers);
        await releaseOfTheQueue;
        await ReleaseNotStartedAsync(notStarted, record.Token);
    }

    private static List<T> TakeQueued(ChannelReader<T> reader)
    {
        List<T> queued = [];
        while (reader.TryRead(out var message))
        {
            queued.Add(message);
        }

        return queued;
    }

    public async ValueTask<FailureOr<DispatchSummary>> RunOnceAsync(int batchSize, CancellationToken ct)
    {
        await work.BeforeBatchAsync(ct);
        var claimed = await ClaimSafelyAsync(batchSize, time.GetUtcNowDateTime(), ct);
        if (claimed.IsFailure)
        {
            return claimed.Failure;
        }

        work.AfterClaim(claimed.Value);
        var messages = claimed.Value.Messages;
        var outcomes = new ItemOutcome[messages.Count];
        var states = new int[messages.Count];
        using var record = new RecordToken(time, ct);
        var processing = Parallel.ForAsync(
            0, messages.Count,
            new ParallelOptions { MaxDegreeOfParallelism = options.MaxDegreeOfParallelism, CancellationToken = ct },
            async (position, token) =>
            {
                if (LeaseEndsSoon(messages[position]) is null && TryStart(states, position))
                {
                    outcomes[position] = (await work.ProcessAsync(messages[position], record.Token, token)).Outcome;
                }
            });
        try
        {
            await processing.WaitAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await Task.WhenAll(
                ReleaseNotStartedAsync(TakeNotStarted(messages, states), record.Token).AsTask(), EndOfTheStartedAsync(processing, ct));
            throw;
        }

        await ReleaseNotStartedAsync(TakeNotStarted(messages, states), record.Token);
        ct.ThrowIfCancellationRequested();
        return new DispatchSummary(
            messages.Count, outcomes.Count(static o => o == ItemOutcome.Succeeded), outcomes.Count(static o => o == ItemOutcome.Retried),
            outcomes.Count(static o => o == ItemOutcome.Failed));
    }

    private static bool TryStart(int[] states, int position) =>
        Interlocked.CompareExchange(ref states[position], _positionStarted, _positionNotStarted) == _positionNotStarted;

    /// <summary>Takes each position that did not start, or gives null for none, so a batch whose positions all started allocates no list.</summary>
    private static List<T>? TakeNotStarted(IReadOnlyList<T> messages, int[] states)
    {
        List<T>? notStarted = null;
        for (var position = 0; position < messages.Count; position++)
        {
            if (Interlocked.CompareExchange(ref states[position], _positionReleased, _positionNotStarted) == _positionNotStarted)
            {
                (notStarted ??= []).Add(messages[position]);
            }
        }

        return notStarted;
    }

    private static async Task EndOfTheStartedAsync(Task processing, CancellationToken ct)
    {
        try
        {
            await processing;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }

    private async Task ClaimUntilCancelledAsync(Channel<T> queue, CancellationToken ct)
    {
        var pollDelay = options.PollInterval;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var free = options.QueueCapacity - queue.Reader.Count;
                if (free <= 0)
                {
                    await queue.Writer.WaitToWriteAsync(ct);
                    continue;
                }

                pollDelay = await ClaimOneRoundSafelyAsync(queue.Writer, free, pollDelay, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }

    private async ValueTask<TimeSpan> ClaimOneRoundSafelyAsync(ChannelWriter<T> writer, int free, TimeSpan pollDelay, CancellationToken ct)
    {
        try
        {
            return await ClaimOneRoundAsync(writer, free, pollDelay, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            RecordClaim(time.GetUtcNowDateTime(), FailureTypes.Exception);
            logger.ClaimRoundFailed(work.Topic.Name, pollDelay.TotalSeconds, exception);
            await Task.Delay(pollDelay, time, ct);
            return Longer(pollDelay);
        }
    }

    private async ValueTask<TimeSpan> ClaimOneRoundAsync(ChannelWriter<T> writer, int free, TimeSpan pollDelay, CancellationToken ct)
    {
        await work.BeforeClaimAsync(ct);
        ForgetGivenTime();
        var nowUtc = time.GetUtcNowDateTime();
        var claimed = await ClaimSafelyAsync(free, nowUtc, ct);
        if (claimed.IsFailure)
        {
            await WaitAsync(nowUtc + pollDelay, ct);
            return Longer(pollDelay);
        }

        var wakeAtUtc = work.AfterClaim(claimed.Value);
        foreach (var message in claimed.Value.Messages)
        {
            writer.TryWrite(message);
        }

        var count = claimed.Value.Messages.Count;
        if (count >= free)
        {
            return options.PollInterval;
        }

        var pollAtUtc = options.EnablePolling ? nowUtc + pollDelay : (DateTime?)null;
        var signalled = await WaitAsync(Earliest(wakeAtUtc, pollAtUtc), ct);
        return signalled || count > 0 ? options.PollInterval : Longer(pollDelay);
    }

    private async ValueTask<FailureOr<ClaimResult<T>>> ClaimSafelyAsync(int maxCount, DateTime nowUtc, CancellationToken ct)
    {
        try
        {
            var claimed = await work.ClaimAsync(maxCount, nowUtc, ct);
            RecordClaim(nowUtc, claimed.IsFailure ? claimed.Failure.Type : null);
            return claimed;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            RecordClaim(nowUtc, FailureTypes.Exception);
            return Boundary.FailureOf(exception);
        }
    }

    /// <summary>Writes the error before the time, so a reader that reads the time first sees the error of that claim.</summary>
    private void RecordClaim(DateTime nowUtc, FailureType? error)
    {
        _lastClaimError = error;
        Volatile.Write(ref _lastClaimTicks, nowUtc.Ticks);
    }

    /// <returns>True when a signal woke the loop, and false when a due time came.</returns>
    private async ValueTask<bool> WaitAsync(DateTime? deadlineUtc, CancellationToken ct)
    {
        var wake = Wake.TimeGiven;
        while (wake == Wake.TimeGiven)
        {
            wake = await WaitUntilTheEarliestTimeAsync(deadlineUtc, ct);
        }

        return wake == Wake.Signal;
    }

    private async ValueTask<Wake> WaitUntilTheEarliestTimeAsync(DateTime? deadlineUtc, CancellationToken ct)
    {
        var dueUtc = EarliestWithGivenTime(deadlineUtc);
        var delay = dueUtc - time.GetUtcNowDateTime();
        if (delay <= TimeSpan.Zero)
        {
            return Wake.Due;
        }

        using var timeout = TimeoutAfter(delay);
        using var wake = WakeOnTimeoutOrStop(timeout, ct);
        if (!Publish(wake, dueUtc))
        {
            return Wake.TimeGiven;
        }

        try
        {
            return await WaitForTheSignalAsync(dueUtc, timeout, wake.Token, ct);
        }
        finally
        {
            Unpublish();
        }
    }

    private async ValueTask<Wake> WaitForTheSignalAsync(
        DateTime? dueUtc, CancellationTokenSource? timeout, CancellationToken wake, CancellationToken ct)
    {
        var error = await signal.WaitAsync(work.Topic, wake);
        ct.ThrowIfCancellationRequested();
        return IsBroken(error) ? await WaitForTheBrokenSignalAsync(dueUtc, timeout, wake, ct) : WakeOf(error, timeout);
    }

    private CancellationTokenSource? TimeoutAfter(TimeSpan? delay) =>
        delay is { } wait ? new CancellationTokenSource(wait, time) : null;

    private static CancellationTokenSource WakeOnTimeoutOrStop(CancellationTokenSource? timeout, CancellationToken ct) =>
        timeout is null
            ? CancellationTokenSource.CreateLinkedTokenSource(ct)
            : CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);

    private static bool IsBroken(Failure? error) => error is not null && error.Type != FailureTypes.OperationCancelled;

    private static Wake WakeOf(Failure? error, CancellationTokenSource? timeout) =>
        error is null ? Wake.Signal : WakeOfACancelledWait(timeout);

    private static Wake WakeOfACancelledWait(CancellationTokenSource? timeout) =>
        timeout?.IsCancellationRequested == true ? Wake.Due : Wake.TimeGiven;

    private async ValueTask<Wake> WaitForTheBrokenSignalAsync(
        DateTime? dueUtc, CancellationTokenSource? timeout, CancellationToken wake, CancellationToken ct)
    {
        var nowUtc = time.GetUtcNowDateTime();
        var delay = (dueUtc ?? nowUtc + options.PollInterval) - nowUtc;
        try
        {
            await Task.Delay(delay > TimeSpan.Zero ? delay : TimeSpan.Zero, time, wake);
            return Wake.Due;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return WakeOfACancelledWait(timeout);
        }
    }

    /// <summary>
    /// Releases the claimed messages that did not start: at the stop (D458), and the positions of a batch whose lease ends
    /// within the margin (D512). The stop cancels the token of the loop, so the release runs with the record token of D383.
    /// An error or an exception of the store gives the event 1407, and the
    /// messages wait for the end of their lease. A release of one message or more notifies the topic, so a loop of another
    /// process claims them at once. An error or an exception of the notify gives the event 1408, and does not leave
    /// <c>RunAsync</c> (D464).
    /// </summary>
    private async ValueTask ReleaseNotStartedAsync(List<T>? messages, CancellationToken recordCt)
    {
        if (messages is null or { Count: 0 })
        {
            return;
        }

        var released = await ReleaseSafelyAsync(messages, recordCt);
        if (released.IsFailure)
        {
            var error = released.Failure;
            logger.ClaimedMessagesReleaseFailed(work.Topic.Name, messages.Count, error.Type.Code, error.Type.Name, error.Message, error.Exception);
            return;
        }

        logger.ClaimedMessagesReleased(work.Topic.Name, released.Value, messages.Count);
        if (released.Value > 0 && await signal.NotifySafelyAsync(work.Topic, recordCt) is { } notifyError)
        {
            logger.ReleasedMessagesNotifyFailed(
                work.Topic.Name, notifyError.Type.Code, notifyError.Type.Name, notifyError.Message, notifyError.Exception);
        }
    }

    private async ValueTask<FailureOr<int>> ReleaseSafelyAsync(IReadOnlyList<T> messages, CancellationToken recordCt)
    {
        try
        {
            // The record token, not ct, on purpose (D383): the stop of the host must not cancel the release of the messages that did not start.
            return await work.ReleaseAsync(messages, time.GetUtcNowDateTime(), recordCt);
        }
        catch (Exception exception)
        {
            return Boundary.FailureOf(exception);
        }
    }

    private async Task WorkAsync(ChannelReader<T> reader, List<T> notStarted, CancellationToken recordCt, CancellationToken ct)
    {
        try
        {
            await foreach (var message in reader.ReadAllAsync(ct))
            {
                if (ct.IsCancellationRequested)
                {
                    KeepNotStarted(notStarted, message);
                    return;
                }

                if (await ProcessOneAsync(message, recordCt, ct) is { } giveAtUtc)
                {
                    Give(giveAtUtc);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
    }

    private void KeepNotStarted(List<T> notStarted, T message)
    {
        lock (_gate)
        {
            notStarted.Add(message);
        }
    }

    /// <summary>
    /// Processes one message of the work queue. A message whose lease ends within the margin gets no work: the worker
    /// releases it, so its claim does not count, and still gives the lease end to the claim loop, so a failed release gets
    /// a claim at the end of the lease (D516).
    /// </summary>
    private async ValueTask<DateTime?> ProcessOneAsync(T message, CancellationToken recordCt, CancellationToken ct)
    {
        if (LeaseEndsSoon(message) is not { } leaseEndUtc)
        {
            return (await work.ProcessAsync(message, recordCt, ct)).GiveAtUtc;
        }

        await ReleaseNotStartedAsync([message], recordCt);
        return leaseEndUtc;
    }

    private DateTime? LeaseEndsSoon(T message) =>
        work.LeaseUntilUtcOf(message) is { } leaseEndUtc && leaseEndUtc <= time.GetUtcNowDateTime() + options.LeaseSafetyMargin
            ? leaseEndUtc
            : null;

    private void Give(DateTime atUtc)
    {
        lock (_gate)
        {
            if (_givenAtUtc is null || atUtc < _givenAtUtc)
            {
                _givenAtUtc = atUtc;
            }

            if (_wake is not null && (_wakeDueUtc is null || atUtc < _wakeDueUtc))
            {
                _wake.Cancel();
            }
        }
    }

    private void ForgetGivenTime()
    {
        lock (_gate)
        {
            _givenAtUtc = null;
        }
    }

    private DateTime? EarliestWithGivenTime(DateTime? deadlineUtc)
    {
        lock (_gate)
        {
            return Earliest(deadlineUtc, _givenAtUtc);
        }
    }

    private bool Publish(CancellationTokenSource wake, DateTime? dueUtc)
    {
        lock (_gate)
        {
            if (Earliest(dueUtc, _givenAtUtc) != dueUtc)
            {
                return false;
            }

            (_wake, _wakeDueUtc) = (wake, dueUtc);
            return true;
        }
    }

    private void Unpublish()
    {
        lock (_gate)
        {
            (_wake, _wakeDueUtc) = (null, null);
        }
    }

    private TimeSpan Longer(TimeSpan pollDelay) =>
        pollDelay * 2 < options.MaxPollInterval ? pollDelay * 2 : options.MaxPollInterval;

    private static DateTime? Earliest(DateTime? first, DateTime? second) =>
        first is null ? second : second is null ? first : first < second ? first : second;
}
