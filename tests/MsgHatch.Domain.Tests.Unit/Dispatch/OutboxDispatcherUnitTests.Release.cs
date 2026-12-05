using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static MsgHatch.Domain.Tests.Unit.TestTypes.OutboxDispatchDoubles;

namespace MsgHatch.Domain.Tests.Unit.Dispatch;

/// <summary>The release of the claimed messages that did not start, at the stop of a dispatch loop of the outbox (D457, D458).</summary>
public sealed partial class OutboxDispatcherUnitTests
{
    private static readonly DispatchTopic _topic = DispatchTopic.ForChannel(TestChannel.Id);

    [Fact]
    public async Task RunAsync_StopThatReleasesAMessage_NotifiesTheTopicOfTheChannelOneTime_D458()
    {
        // Arrange
        var signal = ASignalThatDoesNotWork();
        await using var provider = BuildWithAStopAfterTheFirstSend(b => b.UseDispatchSignal(_ => signal), out var stopAsync);

        // Act
        await stopAsync();

        // Assert
        _ = signal.Received(1).NotifyAsync(_topic, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_StopThatReleasesNoMessage_NotifiesNoTopicAndLogsTheEvent1406WithBothCounts_D458()
    {
        // Arrange
        var signal = ASignalThatDoesNotWork();
        _doubles.Store.ReleaseAsync(default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(ErrorOr<int>.ForValue(0)));
        await using var provider = BuildWithAStopAfterTheFirstSend(b => b.UseDispatchSignal(_ => signal), out var stopAsync);

        // Act
        await stopAsync();

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1406);
        Assert.Equal(
            (LogLevel.Information, _topic.Name, "0", "2"),
            (record.Level, record.GetStructuredStateValue("Topic"), record.GetStructuredStateValue("Released"), record.GetStructuredStateValue("Count")));
        _ = signal.DidNotReceiveWithAnyArgs().NotifyAsync(default, Ct);
    }

    [Fact]
    public async Task RunAsync_StoreErrorAtTheRelease_LogsTheEvent1407WithTheErrorCodeAndReturns_D458()
    {
        // Arrange
        _doubles.Store.ReleaseAsync(default!, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult<ErrorOr<int>>(new Error(Errors.Unavailable)));
        await using var provider = BuildWithAStopAfterTheFirstSend(more: null, out var stopAsync);

        // Act
        var exception = await Record.ExceptionAsync(stopAsync);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1407);
        Assert.Equal(
            ((Exception?)null, LogLevel.Warning, Errors.Unavailable.Code.ToString(System.Globalization.CultureInfo.InvariantCulture), "2"),
            (exception, record.Level, record.GetStructuredStateValue("ErrorCode"), record.GetStructuredStateValue("Count")));
    }

    [Fact]
    public async Task RunAsync_StoreThrowsAtTheRelease_LogsTheEvent1407WithTheExceptionAndReturns_D458()
    {
        // Arrange
        var thrown = new InvalidOperationException("store");
        _doubles.Store.ReleaseAsync(default!, default, Ct).ThrowsAsyncForAnyArgs(thrown);
        await using var provider = BuildWithAStopAfterTheFirstSend(more: null, out var stopAsync);

        // Act
        var exception = await Record.ExceptionAsync(stopAsync);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1407);
        Assert.Equal(((Exception?)null, thrown), (exception, record.Exception));
    }

    [Fact]
    public async Task RunAsync_StopWithAnEmptyWorkQueue_CallsNoReleaseAndLogsNeitherEvent_D458()
    {
        // Arrange
        await using var provider = _doubles.Build(static o => o.EnablePolling = false, transports: TestTransports.For(TestChannel.Id));
        var running = new RunningLoop(provider.GetRequiredService<IOutboxDispatcher>().RunAsync);
        await _doubles.NextClaimAsync();

        // Act
        await running.DisposeAsync();

        // Assert
        Assert.DoesNotContain(provider.LogRecords(), static r => r.Id.Id is 1406 or 1407);
        _ = _doubles.Store.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, default, Ct);
    }

    [Fact]
    public async Task DispatchPendingAsync_CancelDuringTheFirstSendOfThree_ReleasesTheTwoThatDidNotStartAndGivesTheCancel_D458()
    {
        // Arrange
        OutgoingMessage[] messages = [AMessage(), AMessage(), AMessage()];
        _doubles.ClaimsGive(TestChannel.Id, Claim(messages));
        var sendStarted = new TaskCompletionSource();
        await using var provider = _doubles.Build(
            static o => o.MaxDegreeOfParallelism = 1, transports: TestTransports.NeverCompleting(TestChannel.Id, sendStarted));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var dispatching = provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, stop.Token).AsTask();
        await sendStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        await stop.CancelAsync();

        // Assert
        var summary = await dispatching.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        var release = await _doubles.NextReleaseAsync();
        OutgoingMessage[] notStarted = [messages[1], messages[2]];
        Assert.Equal(notStarted, release.Messages);
        Assert.Equal((Errors.OperationCancelled, false), (summary.Error?.Type, release.TokenCancelled));
    }

    private static IDispatchSignal ASignalThatDoesNotWork()
    {
        var signal = Substitute.For<IDispatchSignal>();
        signal.WaitAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult<Error?>(new Error(Errors.Unavailable)));
        return signal;
    }

    /// <summary>
    /// Starts a loop with one worker, whose send of the first of three claimed messages never completes. The stop then
    /// releases the two other messages.
    /// </summary>
    private ServiceProvider BuildWithAStopAfterTheFirstSend(Action<MsgHatchBuilder>? more, out Func<Task> stopAsync)
    {
        _doubles.ClaimsGive(TestChannel.Id, Claim(AMessage(), AMessage(), AMessage()));
        var sendStarted = new TaskCompletionSource();
        var provider = _doubles.Build(
            static o => (o.EnablePolling, o.MaxDegreeOfParallelism, o.QueueCapacity) = (false, 1, 4), more,
            TestTransports.NeverCompleting(TestChannel.Id, sendStarted));
        var running = new RunningLoop(provider.GetRequiredService<IOutboxDispatcher>().RunAsync);
        stopAsync = async () =>
        {
            await sendStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
            await running.DisposeAsync();
        };
        return provider;
    }
}
