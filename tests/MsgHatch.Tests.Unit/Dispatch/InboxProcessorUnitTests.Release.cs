using System.Globalization;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MsgHatch.Tests.Unit.Dispatch;

/// <summary>The release of the claimed messages that did not start, at the stop of the dispatch loop of the inbox (D457, D458).</summary>
public sealed partial class InboxProcessorUnitTests
{
    private static readonly DateTime _leaseEndOfTheClaim = TestHost.Start.UtcDateTime.AddSeconds(60);

    [Fact]
    public async Task RunAsync_StopDuringTheFirstOfThreeRoutes_ReleasesTheTwoThatDidNotStartInTheStore_D458()
    {
        // Arrange
        await using var provider = Build(OneWorker());
        ReceivedMessage[] messages = [await AddAsync(provider, AMessage()), await AddAsync(provider, AMessage()), await AddAsync(provider, AMessage())];
        var running = await RunUntilTheFirstRouteAsync(provider);

        // Act
        await running.DisposeAsync();

        // Assert
        DateTime?[] leases = [null, null, _leaseEndOfTheClaim];
        Assert.Equal(leases, messages.Select(m => Stored(provider, m).Delivery.LeaseUntilUtc).Order());
    }

    [Fact]
    public async Task RunAsync_StopThatReleasesAMessage_NotifiesTheInboxTopicOneTime_D458()
    {
        // Arrange
        var signal = AnInboxSignalThatDoesNotWork();
        var notified = SignalsTheNotify(signal);
        await using var provider = Build(OneWorker(b => b.UseDispatchSignal(_ => signal)));
        await AddAsync(provider, AMessage());
        await AddAsync(provider, AMessage());
        var running = await RunUntilTheFirstRouteAsync(provider, notified.Task);

        // Act
        await running.DisposeAsync();

        // Assert
        _ = signal.Received(1).NotifyAsync(DispatchTopic.Inbox, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_StopThatReleasesNoMessage_NotifiesNoTopicAndLogsTheEvent1406WithBothCounts_D458()
    {
        // Arrange
        var signal = AnInboxSignalThatDoesNotWork();
        var store = AStoreThatClaimsOnce(AMessage(), AMessage(), AMessage());
        store.ReleaseAsync(default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<int>.ForValue(0)));
        var releaseStarted = SignalsTheRelease(store);
        await using var provider = Build(OneWorker(b => b.UseInboxDispatchStore(_ => store).UseDispatchSignal(_ => signal)));
        var running = await RunUntilTheFirstRouteAsync(provider, releaseStarted.Task);

        // Act
        await running.DisposeAsync();

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1406);
        Assert.Equal(
            (LogLevel.Information, DispatchTopic.Inbox.Name, "0", "2"),
            (record.Level, record.GetStructuredStateValue("Topic"), record.GetStructuredStateValue("Released"), record.GetStructuredStateValue("Count")));
        _ = signal.DidNotReceiveWithAnyArgs().NotifyAsync(default, Ct);
    }

    [Fact]
    public async Task RunAsync_StoreErrorAtTheRelease_LogsTheEvent1407WithTheErrorCodeAndReturns_D458()
    {
        // Arrange
        var store = AStoreThatClaimsOnce(AMessage(), AMessage(), AMessage());
        store.ReleaseAsync(default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<FailureOr<int>>(new Failure(FailureTypes.Unavailable)));
        var releaseStarted = SignalsTheRelease(store);
        await using var provider = Build(OneWorker(b => b.UseInboxDispatchStore(_ => store)));
        var running = await RunUntilTheFirstRouteAsync(provider, releaseStarted.Task);

        // Act
        var exception = await Record.ExceptionAsync(running.DisposeAsync().AsTask);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1407);
        Assert.Equal(
            ((Exception?)null, LogLevel.Warning, FailureTypes.Unavailable.Code.ToString(CultureInfo.InvariantCulture), "2"),
            (exception, record.Level, record.GetStructuredStateValue("ErrorCode"), record.GetStructuredStateValue("Count")));
    }

    [Fact]
    public async Task RunAsync_StoreThrowsAtTheRelease_LogsTheEvent1407WithTheExceptionAndReturns_D458()
    {
        // Arrange
        var thrown = new InvalidOperationException("store");
        var store = AStoreThatClaimsOnce(AMessage(), AMessage(), AMessage());
        store.ReleaseAsync(default!, default, Ct).ThrowsAsyncForAnyArgs(thrown);
        var releaseStarted = SignalsTheRelease(store);
        await using var provider = Build(OneWorker(b => b.UseInboxDispatchStore(_ => store)));
        var running = await RunUntilTheFirstRouteAsync(provider, releaseStarted.Task);

        // Act
        var exception = await Record.ExceptionAsync(running.DisposeAsync().AsTask);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1407);
        Assert.Equal(((Exception?)null, thrown), (exception, record.Exception));
    }

    [Fact]
    public async Task RunAsync_StopWithAnEmptyWorkQueue_CallsNoReleaseAndLogsNeitherEvent_D458()
    {
        // Arrange
        var claims = Channel.CreateUnbounded<DateTime>();
        var store = Substitute.For<IInboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, Ct).ReturnsForAnyArgs(call => Claimed(claims, call.ArgAt<DateTime>(1)));
        await using var provider = Build(OneWorker(b => b.UseInboxDispatchStore(_ => store)));
        var running = new RunningLoop(provider.GetRequiredService<IInboxProcessor>().RunAsync);
        await claims.Reader.ReadAsync(Ct);

        // Act
        await running.DisposeAsync();

        // Assert
        Assert.DoesNotContain(provider.LogRecords(), static r => r.Id.Id is 1406 or 1407);
        _ = store.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, default, Ct);
    }

    [Fact]
    public async Task ProcessPendingAsync_CancelDuringTheFirstRouteOfThree_ReleasesTheTwoThatDidNotStartAndGivesTheCancel_D458()
    {
        // Arrange
        await using var provider = Build(OneWorker());
        ReceivedMessage[] messages = [await AddAsync(provider, AMessage()), await AddAsync(provider, AMessage()), await AddAsync(provider, AMessage())];
        var routeStarted = new TaskCompletionSource();
        RouterNeverCompletes(routeStarted);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var processing = provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, stop.Token).AsTask();
        await routeStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        await stop.CancelAsync();

        // Assert
        var summary = await processing.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        DateTime?[] leases = [null, null, _leaseEndOfTheClaim];
        Assert.Equal(FailureTypes.OperationCancelled, summary.Failure?.Type);
        Assert.Equal(leases, messages.Select(m => Stored(provider, m).Delivery.LeaseUntilUtc).Order());
    }

    [Fact]
    public async Task RunAsync_StopDuringARouteThatIgnoresItsToken_ReleasesTheQueuedMessagesBeforeTheRouteEnds_D464()
    {
        // Arrange
        ReceivedMessage[] messages = [AMessage(), AMessage(), AMessage()];
        var store = AStoreThatClaimsOnce(messages);
        var releaseStarted = SignalsTheRelease(store);
        var routeEnds = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var provider = Build(OneWorker(b => b.UseInboxDispatchStore(_ => store)));
        var running = await RunUntilTheFirstRouteAsync(provider, routeEnds.Task);

        // Act
        var stopping = running.StopAsync();
        await releaseStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        routeEnds.SetResult();
        await stopping;

        // Assert
        ReceivedMessage[] notStarted = [messages[1], messages[2]];
        _ = store.Received(1).ReleaseAsync(
            Arg.Is<IReadOnlyList<ReceivedMessage>>(m => m.SequenceEqual(notStarted)), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_NotifyThrowsAfterTheRelease_ReturnsAndLogsTheEvent1406WithTheCount_D464()
    {
        // Arrange
        var signal = AnInboxSignalThatDoesNotWork();
        signal.NotifyAsync(default, Ct).ThrowsAsyncForAnyArgs(new InvalidOperationException("signal"));
        var store = AStoreThatClaimsOnce(AMessage(), AMessage(), AMessage());
        store.ReleaseAsync(default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<int>.ForValue(2)));
        var releaseStarted = SignalsTheRelease(store);
        await using var provider = Build(OneWorker(b => b.UseInboxDispatchStore(_ => store).UseDispatchSignal(_ => signal)));
        var running = await RunUntilTheFirstRouteAsync(provider, releaseStarted.Task);

        // Act
        var exception = await Record.ExceptionAsync(running.DisposeAsync().AsTask);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1406);
        Assert.Equal(((Exception?)null, "2"), (exception, record.GetStructuredStateValue("Released")));
    }

    [Fact]
    public async Task RunAsync_NotifyThrowsAfterTheRelease_LogsTheWarning1408WithTheExceptionError_D464()
    {
        // Arrange
        var signal = AnInboxSignalThatDoesNotWork();
        var thrown = new InvalidOperationException("signal");
        signal.NotifyAsync(default, Ct).ThrowsAsyncForAnyArgs(thrown);
        await using var provider = BuildWithAReleaseOfTwo(signal, out var releaseStarted);
        var running = await RunUntilTheFirstRouteAsync(provider, releaseStarted);

        // Act
        await running.DisposeAsync();

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1408);
        Assert.Equal(
            (LogLevel.Warning, DispatchTopic.Inbox.Name, FailureTypes.Exception.Code.ToString(CultureInfo.InvariantCulture), (Exception?)thrown),
            (record.Level, record.GetStructuredStateValue("Topic"), record.GetStructuredStateValue("ErrorCode"), record.Exception));
    }

    [Fact]
    public async Task RunAsync_NotifyGivesAnErrorAfterTheRelease_LogsTheWarning1408WithTheError_D464()
    {
        // Arrange
        var signal = AnInboxSignalThatDoesNotWork();
        signal.NotifyAsync(default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Unavailable)));
        await using var provider = BuildWithAReleaseOfTwo(signal, out var releaseStarted);
        var running = await RunUntilTheFirstRouteAsync(provider, releaseStarted);

        // Act
        await running.DisposeAsync();

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1408);
        Assert.Equal(
            (LogLevel.Warning, FailureTypes.Unavailable.Code.ToString(CultureInfo.InvariantCulture)),
            (record.Level, record.GetStructuredStateValue("ErrorCode")));
        Assert.Equal(
            "The dispatch loop of inbox released claimed messages that did not start, but the notify of the topic failed: 503 Unavailable (null). The loops of other processes claim them at their next poll",
            record.Message);
    }

    [Theory]
    [InlineData("inside the margin", 5)]
    [InlineData("at the end of the margin", 10)]
    public async Task ProcessPendingAsync_MessageWhoseLeaseEndsWithinTheSafetyMargin_RunsNoPipelineAndReleasesIt(string row, int leaseSeconds)
    {
        // Arrange
        var message = AMessage() with { Delivery = TestMessages.ADeliveryState() with { LeaseUntilUtc = _time.UtcNow.AddSeconds(leaseSeconds) } };
        var store = AStoreThatClaimsOnce(message);
        store.ReleaseAsync(default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<int>.ForValue(1)));
        await using var provider = Build(more: b => b.UseInboxDispatchStore(_ => store));

        // Act
        var summary = await provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, Ct);

        // Assert
        ReceivedMessage[] released = [message];
        Assert.Equal((row, new DispatchSummary(1, 0, 0, 0)), (row, summary.Value));
        _ = store.Received(1).ReleaseAsync(
            Arg.Is<IReadOnlyList<ReceivedMessage>>(m => m.SequenceEqual(released)), _time.UtcNow,
            Arg.Is<CancellationToken>(static token => !token.IsCancellationRequested));
        _ = _router.DidNotReceiveWithAnyArgs().RouteAsync(default!, Ct);
        _ = store.DidNotReceiveWithAnyArgs().CompleteAsync(default!, default, Ct);
        _ = store.DidNotReceiveWithAnyArgs().FailAsync(default!, default!, default, default, Ct);
    }

    [Fact]
    public async Task RunAsync_NotifyWorksAfterTheRelease_LogsNoEvent1408_D464()
    {
        // Arrange
        var signal = AnInboxSignalThatDoesNotWork();
        await using var provider = BuildWithAReleaseOfTwo(signal, out var releaseStarted);
        var running = await RunUntilTheFirstRouteAsync(provider, releaseStarted);

        // Act
        await running.DisposeAsync();

        // Assert
        _ = signal.Received(1).NotifyAsync(DispatchTopic.Inbox, Arg.Any<CancellationToken>());
        Assert.DoesNotContain(provider.LogRecords(), static r => r.Id.Id == 1408);
    }

    [Fact]
    public async Task ProcessPendingAsync_CancelDuringARouteThatIgnoresItsToken_ReleasesTheTwoThatDidNotStartBeforeTheRouteEnds_D464()
    {
        // Arrange
        ReceivedMessage[] messages = [AMessage(), AMessage(), AMessage()];
        var store = AStoreThatClaimsOnce(messages);
        var releaseStarted = SignalsTheRelease(store);
        var routeStarted = new TaskCompletionSource();
        var routeEnds = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        RouterEndsAfter(routeStarted, routeEnds.Task);
        await using var provider = Build(OneWorker(b => b.UseInboxDispatchStore(_ => store)));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var processing = provider.GetRequiredService<IInboxProcessor>().ProcessPendingAsync(10, stop.Token).AsTask();
        await routeStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        await stop.CancelAsync();
        await releaseStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        routeEnds.SetResult();

        // Assert
        var summary = await processing.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        ReceivedMessage[] notStarted = [messages[1], messages[2]];
        Assert.Equal(FailureTypes.OperationCancelled, summary.Failure?.Type);
        _ = store.Received(1).ReleaseAsync(
            Arg.Is<IReadOnlyList<ReceivedMessage>>(m => m.SequenceEqual(notStarted)), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    private static Action<MsgHatchBuilder> OneWorker(Action<MsgHatchBuilder>? more = null) => b =>
    {
        b.ConfigureInboxDispatch(static o => (o.EnablePolling, o.MaxDegreeOfParallelism) = (false, 1));
        more?.Invoke(b);
    };

    /// <summary>Starts the loop, and waits for the first route, which never completes. The other claimed messages stay in the work queue.</summary>
    private async Task<RunningLoop> RunUntilTheFirstRouteAsync(ServiceProvider provider)
    {
        var routeStarted = new TaskCompletionSource();
        RouterNeverCompletes(routeStarted);
        var running = new RunningLoop(provider.GetRequiredService<IInboxProcessor>().RunAsync);
        await routeStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        return running;
    }

    /// <summary>Starts the loop, and waits for the first route, which ignores its token and ends only after <paramref name="routeEnds"/>.</summary>
    private async Task<RunningLoop> RunUntilTheFirstRouteAsync(ServiceProvider provider, Task routeEnds)
    {
        var routeStarted = new TaskCompletionSource();
        RouterEndsAfter(routeStarted, routeEnds);
        var running = new RunningLoop(provider.GetRequiredService<IInboxProcessor>().RunAsync);
        await routeStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        return running;
    }

    private void RouterEndsAfter(TaskCompletionSource routeStarted, Task routeEnds) =>
        _router.RouteAsync(default!, Ct).ReturnsForAnyArgs(call => EndAfterAsync(routeStarted, routeEnds, call.ArgAt<CancellationToken>(1)));

    private static async ValueTask<FailureOr<IReadOnlyList<MessageRoute>>> EndAfterAsync(
        TaskCompletionSource routeStarted, Task routeEnds, CancellationToken ct)
    {
        routeStarted.TrySetResult();
        await routeEnds.WaitAsync(TestHost.HangGuard, TimeProvider.System, CancellationToken.None);
        ct.ThrowIfCancellationRequested();
        return FailureOr<IReadOnlyList<MessageRoute>>.ForValue([]);
    }

    private static TaskCompletionSource SignalsTheRelease(IInboxDispatchStore store)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.WhenForAnyArgs(static s => s.ReleaseAsync(default!, default, default)).Do(_ => started.TrySetResult());
        return started;
    }

    private static TaskCompletionSource SignalsTheNotify(IDispatchSignal signal)
    {
        var notified = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        signal.WhenForAnyArgs(static s => s.NotifyAsync(default, default)).Do(_ => notified.TrySetResult());
        return notified;
    }

    private void RouterNeverCompletes(TaskCompletionSource routeStarted) =>
        _router.RouteAsync(default!, Ct).ReturnsForAnyArgs(call => WaitUntilCancelledAsync(routeStarted, call.ArgAt<CancellationToken>(1)));

    private static async ValueTask<FailureOr<IReadOnlyList<MessageRoute>>> WaitUntilCancelledAsync(TaskCompletionSource routeStarted, CancellationToken ct)
    {
        routeStarted.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, ct);
        return FailureOr<IReadOnlyList<MessageRoute>>.ForValue([]);
    }

    private static IInboxDispatchStore AStoreThatClaimsOnce(params ReceivedMessage[] messages)
    {
        var store = Substitute.For<IInboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, Ct).ReturnsForAnyArgs(
            ValueTask.FromResult(FailureOr<ClaimResult<ReceivedMessage>>.ForValue(new ClaimResult<ReceivedMessage>(messages, null))),
            ValueTask.FromResult(FailureOr<ClaimResult<ReceivedMessage>>.ForValue(new ClaimResult<ReceivedMessage>([], null))));
        return store;
    }

    private ServiceProvider BuildWithAReleaseOfTwo(IDispatchSignal signal, out Task releaseStarted)
    {
        var store = AStoreThatClaimsOnce(AMessage(), AMessage(), AMessage());
        store.ReleaseAsync(default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<int>.ForValue(2)));
        releaseStarted = SignalsTheRelease(store).Task;
        return Build(OneWorker(b => b.UseInboxDispatchStore(_ => store).UseDispatchSignal(_ => signal)));
    }

    private static IDispatchSignal AnInboxSignalThatDoesNotWork()
    {
        var signal = Substitute.For<IDispatchSignal>();
        signal.WaitAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Unavailable)));
        return signal;
    }
}
