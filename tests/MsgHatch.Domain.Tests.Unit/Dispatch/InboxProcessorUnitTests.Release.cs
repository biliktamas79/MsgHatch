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
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MsgHatch.Domain.Tests.Unit.Dispatch;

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
        await using var provider = Build(OneWorker(b => b.UseDispatchSignal(_ => signal)));
        await AddAsync(provider, AMessage());
        await AddAsync(provider, AMessage());
        var running = await RunUntilTheFirstRouteAsync(provider);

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
        store.ReleaseAsync(default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<int>.ForValue(0)));
        await using var provider = Build(OneWorker(b => b.UseInboxDispatchStore(_ => store).UseDispatchSignal(_ => signal)));
        var running = await RunUntilTheFirstRouteAsync(provider);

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
        store.ReleaseAsync(default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<ErrorOr<int>>(new Error(Errors.Unavailable)));
        await using var provider = Build(OneWorker(b => b.UseInboxDispatchStore(_ => store)));
        var running = await RunUntilTheFirstRouteAsync(provider);

        // Act
        var exception = await Record.ExceptionAsync(running.DisposeAsync().AsTask);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1407);
        Assert.Equal(
            ((Exception?)null, LogLevel.Warning, Errors.Unavailable.Code.ToString(CultureInfo.InvariantCulture), "2"),
            (exception, record.Level, record.GetStructuredStateValue("ErrorCode"), record.GetStructuredStateValue("Count")));
    }

    [Fact]
    public async Task RunAsync_StoreThrowsAtTheRelease_LogsTheEvent1407WithTheExceptionAndReturns_D458()
    {
        // Arrange
        var thrown = new InvalidOperationException("store");
        var store = AStoreThatClaimsOnce(AMessage(), AMessage(), AMessage());
        store.ReleaseAsync(default!, default, Ct).ThrowsAsyncForAnyArgs(thrown);
        await using var provider = Build(OneWorker(b => b.UseInboxDispatchStore(_ => store)));
        var running = await RunUntilTheFirstRouteAsync(provider);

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
        Assert.Equal(Errors.OperationCancelled, summary.Error?.Type);
        Assert.Equal(leases, messages.Select(m => Stored(provider, m).Delivery.LeaseUntilUtc).Order());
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

    private void RouterNeverCompletes(TaskCompletionSource routeStarted) =>
        _router.RouteAsync(default!, Ct).ReturnsForAnyArgs(call => WaitUntilCancelledAsync(routeStarted, call.ArgAt<CancellationToken>(1)));

    private static async ValueTask<ErrorOr<IReadOnlyList<MessageRoute>>> WaitUntilCancelledAsync(TaskCompletionSource routeStarted, CancellationToken ct)
    {
        routeStarted.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, ct);
        return ErrorOr<IReadOnlyList<MessageRoute>>.ForValue([]);
    }

    private static IInboxDispatchStore AStoreThatClaimsOnce(params ReceivedMessage[] messages)
    {
        var store = Substitute.For<IInboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, Ct).ReturnsForAnyArgs(
            ValueTask.FromResult(ErrorOr<ClaimResult<ReceivedMessage>>.ForValue(new ClaimResult<ReceivedMessage>(messages, null))),
            ValueTask.FromResult(ErrorOr<ClaimResult<ReceivedMessage>>.ForValue(new ClaimResult<ReceivedMessage>([], null))));
        return store;
    }

    private static IDispatchSignal AnInboxSignalThatDoesNotWork()
    {
        var signal = Substitute.For<IDispatchSignal>();
        signal.WaitAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult<Error?>(new Error(Errors.Unavailable)));
        return signal;
    }
}
