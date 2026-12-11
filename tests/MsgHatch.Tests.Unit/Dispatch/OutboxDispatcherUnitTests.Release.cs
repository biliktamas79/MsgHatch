using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Outbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static MsgHatch.Tests.Unit.TestTypes.OutboxDispatchDoubles;

namespace MsgHatch.Tests.Unit.Dispatch;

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
        _doubles.ReleaseGives(0);
        await using var provider = BuildWithAStopAfterTheFirstSend(b => b.UseDispatchSignal(_ => signal), out var stopAsync);

        // Act
        await stopAsync();

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1406);
        Assert.Equal(
            (LogLevel.Information, _topic.Name, "0", "2"),
            (record.Level, record.GetStructuredStateValue("Topic"), record.GetStructuredStateValue("Released"), record.GetStructuredStateValue("Count")));
        Assert.Equal($"The dispatch loop of {_topic.Name} released 0 of 2 claimed messages that did not start", record.Message);
        _ = signal.DidNotReceiveWithAnyArgs().NotifyAsync(default, Ct);
    }

    [Fact]
    public async Task RunAsync_StoreErrorAtTheRelease_LogsTheEvent1407WithTheErrorCodeAndReturns_D458()
    {
        // Arrange
        _doubles.ReleaseGives(new Failure(FailureTypes.Unavailable));
        await using var provider = BuildWithAStopAfterTheFirstSend(more: null, out var stopAsync);

        // Act
        var exception = await Record.ExceptionAsync(stopAsync);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1407);
        Assert.Equal(
            ((Exception?)null, LogLevel.Warning, FailureTypes.Unavailable.Code.ToString(System.Globalization.CultureInfo.InvariantCulture), "2"),
            (exception, record.Level, record.GetStructuredStateValue("ErrorCode"), record.GetStructuredStateValue("Count")));
        Assert.Equal(
            $"The dispatch loop of {_topic.Name} did not release 2 claimed messages that did not start: 503 Unavailable (null). They are due again when their lease ends",
            record.Message);
    }

    [Fact]
    public async Task RunAsync_StoreThrowsAtTheRelease_LogsTheEvent1407WithTheExceptionAndReturns_D458()
    {
        // Arrange
        var thrown = new InvalidOperationException("store");
        _doubles.ReleaseThrows(thrown);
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
        Assert.Equal((FailureTypes.OperationCancelled, false), (summary.Failure?.Type, release.TokenCancelled));
    }

    [Fact]
    public async Task RunAsync_StopDuringASendThatIgnoresItsToken_ReleasesTheQueuedMessagesBeforeTheSendEnds_D464()
    {
        // Arrange
        OutgoingMessage[] messages = [AMessage(), AMessage(), AMessage()];
        _doubles.ClaimsGive(TestChannel.Id, Claim(messages));
        var sendStarted = new TaskCompletionSource();
        var sendEnds = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var provider = _doubles.Build(
            static o => (o.EnablePolling, o.MaxDegreeOfParallelism, o.QueueCapacity) = (false, 1, 4),
            transports: TestTransports.EndingAfter(TestChannel.Id, sendStarted, sendEnds.Task));
        var running = new RunningLoop(provider.GetRequiredService<IOutboxDispatcher>().RunAsync);
        await sendStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        var stopping = running.StopAsync();
        var release = await _doubles.NextReleaseAsync();
        sendEnds.SetResult();
        await stopping;

        // Assert
        OutgoingMessage[] notStarted = [messages[1], messages[2]];
        Assert.Equal(notStarted, release.Messages);
        Assert.Equal((false, false), (release.TokenCancelled, _doubles.HasMoreReleases));
    }

    [Fact]
    public async Task RunAsync_NotifyThrowsAfterTheRelease_ReturnsAndLogsTheEvent1406WithTheCount_D464()
    {
        // Arrange
        var signal = ASignalThatDoesNotWork();
        signal.NotifyAsync(default, Ct).ThrowsAsyncForAnyArgs(new InvalidOperationException("signal"));
        await using var provider = BuildWithAStopAfterTheFirstSend(b => b.UseDispatchSignal(_ => signal), out var stopAsync);

        // Act
        var exception = await Record.ExceptionAsync(stopAsync);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1406);
        Assert.Equal(((Exception?)null, "2"), (exception, record.GetStructuredStateValue("Released")));
    }

    [Fact]
    public async Task DispatchPendingAsync_CancelDuringASendThatIgnoresItsToken_ReleasesTheTwoThatDidNotStartBeforeTheSendEnds_D464()
    {
        // Arrange
        OutgoingMessage[] messages = [AMessage(), AMessage(), AMessage()];
        _doubles.ClaimsGive(TestChannel.Id, Claim(messages));
        var sendStarted = new TaskCompletionSource();
        var sendEnds = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var provider = _doubles.Build(
            static o => o.MaxDegreeOfParallelism = 1, transports: TestTransports.EndingAfter(TestChannel.Id, sendStarted, sendEnds.Task));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var dispatching = provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, stop.Token).AsTask();
        await sendStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        await stop.CancelAsync();
        var release = await _doubles.NextReleaseAsync();
        sendEnds.SetResult();

        // Assert
        var summary = await dispatching.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        OutgoingMessage[] notStarted = [messages[1], messages[2]];
        Assert.Equal(notStarted, release.Messages);
        Assert.Equal((FailureTypes.OperationCancelled, false), (summary.Failure?.Type, _doubles.HasMoreReleases));
    }

    private static IDispatchSignal ASignalThatDoesNotWork()
    {
        var signal = Substitute.For<IDispatchSignal>();
        signal.WaitAsync(default, default).ReturnsForAnyArgs(ValueTask.FromResult<Failure?>(new Failure(FailureTypes.Unavailable)));
        return signal;
    }

    /// <summary>
    /// Starts a loop with one worker, whose send of the first of three claimed messages ignores its token, and ends only
    /// after the release starts. The stop then releases the two other messages in one call (D464).
    /// </summary>
    private ServiceProvider BuildWithAStopAfterTheFirstSend(Action<MsgHatchBuilder>? more, out Func<Task> stopAsync)
    {
        _doubles.ClaimsGive(TestChannel.Id, Claim(AMessage(), AMessage(), AMessage()));
        var sendStarted = new TaskCompletionSource();
        var provider = _doubles.Build(
            static o => (o.EnablePolling, o.MaxDegreeOfParallelism, o.QueueCapacity) = (false, 1, 4), more,
            TestTransports.EndingAfter(TestChannel.Id, sendStarted, _doubles.ReleaseStarted));
        var running = new RunningLoop(provider.GetRequiredService<IOutboxDispatcher>().RunAsync);
        stopAsync = async () =>
        {
            await sendStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
            await running.DisposeAsync();
        };
        return provider;
    }
}
