using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Outbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static MsgHatch.Tests.Unit.TestTypes.HealthReports;

namespace MsgHatch.Tests.Unit.Health;

/// <summary>The provider check of an idle channel (D437).</summary>
public sealed partial class ChannelHealthCheckUnitTests
{
    [Fact]
    public async Task CheckHealthAsync_IdleChannelWhoseProviderFails_StartsAProviderCheckThatMarksTheChannelDown_D437()
    {
        // Arrange
        DownChannelsGive();
        MarksChangeTheStoredState();
        var transport = ATransportWhoseCheckGives(new Failure(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);
        await provider.CheckAsync(_name, Ct);

        // Act
        var entry = await provider.CheckUntilAsync(_name, static entry => entry.Data["state"] is "Errors", Ct);

        // Assert
        Assert.Equal(new Dictionary<string, object> { ["state"] = "Errors", ["error"] = "Unavailable", ["sinceUtc"] = _start }, DataOf(entry));
        Assert.Contains(provider.LogRecords(), static record => record.Id.Id == 1402);
    }

    [Fact]
    public async Task CheckHealthAsync_ChannelDownForErrorsWhoseProviderAnswers_StartsAProviderCheckThatMarksTheChannelUp_D437()
    {
        // Arrange
        DownChannelsGive(DownForErrors(TestChannel.Id));
        MarksChangeTheStoredState();
        var transport = ATransportWhoseCheckGives(null);
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);
        await provider.CheckAsync(_name, Ct);

        // Act
        var entry = await provider.CheckUntilAsync(_name, static entry => entry.Data["state"] is "Up", Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Contains(provider.LogRecords(), static record => record.Id.Id == 1403);
    }

    [Fact]
    public async Task CheckHealthAsync_ProviderCheckThatMarksTheChannelUpWithANotifyThatThrows_LogsTheEvents1409And1403_D469()
    {
        // Arrange
        DownChannelsGive(DownForErrors(TestChannel.Id));
        MarksChangeTheStoredState();
        var transport = ATransportWhoseCheckGives(null);
        var signal = Substitute.For<IDispatchSignal>();
        signal.NotifyAsync(default, Ct).ThrowsAsyncForAnyArgs(new InvalidOperationException("signal"));
        await using var provider = _doubles.Build(
            more: builder => builder.WithChannelHealthCheck(TestChannel.Id).UseDispatchSignal(_ => signal), transports: transport);
        await provider.CheckAsync(_name, Ct);

        // Act
        var entry = await provider.CheckUntilAsync(_name, static entry => entry.Data["state"] is "Up", Ct);

        // Assert
        int[] events = [.. provider.LogRecords().Select(static record => record.Id.Id).Where(static id => id is 1403 or 1409)];
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Equal([1409, 1403], events);
    }

    [Fact]
    public async Task CheckHealthAsync_TenRunsDuringAProviderCheck_StartNoSecondProviderCheck_D437()
    {
        // Arrange
        DownChannelsGive();
        var answer = new TaskCompletionSource<Failure?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = ATransportWhoseCheckWaitsFor(answer, started);
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);
        await provider.CheckAsync(_name, Ct);
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => provider.CheckAsync(_name, Ct)));

        // Assert
        await transport.Received(1).CheckHealthAsync(Arg.Any<CancellationToken>());
        answer.SetResult(null);
    }

    [Fact]
    public async Task CheckHealthAsync_RunAfterAProviderCheckWithinProviderCheckAfter_StartsNoSecondProviderCheck_D437()
    {
        // Arrange
        DownChannelsGive();
        MarksChangeTheStoredState();
        var transport = ATransportWhoseCheckGives(new Failure(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);
        await provider.CheckAsync(_name, Ct);
        await provider.CheckUntilAsync(_name, static entry => entry.Data["state"] is "Errors", Ct);
        _doubles.Time.Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromMilliseconds(1));

        // Act
        await provider.CheckAsync(_name, Ct);

        // Assert
        await transport.Received(1).CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_RunAtTheAgeOfProviderCheckAfter_StartsASecondProviderCheck_D437()
    {
        // Arrange
        DownChannelsGive();
        MarksChangeTheStoredState();
        var transport = ATransportWhoseCheckGives(new Failure(FailureTypes.Unavailable), (Failure?)null);
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);
        await provider.CheckAsync(_name, Ct);
        await provider.CheckUntilAsync(_name, static entry => entry.Data["state"] is "Errors", Ct);
        _doubles.Time.Advance(TimeSpan.FromMinutes(5));

        // Act
        var entry = await provider.CheckUntilAsync(_name, static entry => entry.Data["state"] is "Up", Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_ProviderCheckThatMarksTheChannelUpDuringARead_GivesUpAfterTheRead_D437()
    {
        // Arrange
        var readStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readEnd = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        DownChannelsGiveInTurn(
            static _ => Answered(DownForErrors(TestChannel.Id)), _ => AnsweredAtTheEndOf(readStarted, readEnd.Task, DownForErrors(TestChannel.Id)));
        var markedUp = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MarkUpChangesTheStoredState(markedUp);
        var answer = new TaskCompletionSource<Failure?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondCall = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = ATransportWhoseFirstCheckWaitsFor(answer, started, secondCall);
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);
        await provider.CheckAsync(_name, Ct);
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(5));
        await provider.CheckAsync(_name, Ct);
        await readStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        answer.SetResult(null);
        await markedUp.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        _doubles.Time.Advance(TimeSpan.FromMinutes(5));
        await provider.CheckUntilAsync(_name, _ => secondCall.Task.IsCompleted, Ct);
        readEnd.SetResult();

        // Act
        var entry = await provider.CheckUntilAsync(_name, static entry => entry.Data["state"] is "Up", Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        await _doubles.Store.Received(3).GetDownChannelsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_ProviderCheckThatMarksTheChannelUpWhileAnAbandonedReadRuns_RefreshesAfterTheEndOfTheRead_D574()
    {
        // Arrange
        var readStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readEnd = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        DownChannelsGiveInTurn(_ => AnsweredAtTheEndOf(readStarted, readEnd.Task, DownForErrors(TestChannel.Id)));
        var markedUp = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MarkUpChangesTheStoredState(markedUp);
        var answer = new TaskCompletionSource<Failure?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondCall = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = ATransportWhoseFirstCheckWaitsFor(answer, started, secondCall);
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);
        var first = provider.CheckAsync(_name, Ct);
        await readStarted.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(30));
        await first.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        answer.SetResult(null);
        await markedUp.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        _doubles.Time.Advance(TimeSpan.FromMinutes(5));
        await provider.CheckUntilAsync(_name, _ => secondCall.Task.IsCompleted, Ct);
        readEnd.SetResult();

        // Act
        var entry = await provider.CheckUntilAsync(_name, static entry => entry.Data["state"] is "Up", Ct);

        // Assert
        Assert.Equal(new Dictionary<string, object> { ["state"] = "Up" }, DataOf(entry));
        await _doubles.Store.Received(2).GetDownChannelsAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(29_999, false)]
    [InlineData(30_000, true)]
    public async Task CheckHealthAsync_ProviderCheckThatDoesNotEnd_IsCancelledAt30Seconds_D437(int waitMilliseconds, bool expectedCancelled)
    {
        // Arrange
        DownChannelsGive();
        var firstCall = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = ATransportWhoseChecksWaitForTheirToken(firstCall, new TaskCompletionSource());
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);
        await provider.CheckAsync(_name, Ct);
        var token = await firstCall.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        _doubles.Time.Advance(TimeSpan.FromMilliseconds(waitMilliseconds));

        // Assert
        Assert.Equal(expectedCancelled, token.IsCancellationRequested);
    }

    [Fact]
    public async Task CheckHealthAsync_RunsAfterAProviderCheckThatStoppedAt30Seconds_StartANewProviderCheck_D437()
    {
        // Arrange
        DownChannelsGive();
        var firstCall = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondCall = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = ATransportWhoseChecksWaitForTheirToken(firstCall, secondCall);
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);
        await provider.CheckAsync(_name, Ct);
        await firstCall.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(30));

        // Act
        await provider.CheckUntilAsync(_name, _ => MovesTheTimeUntil(secondCall.Task), Ct);

        // Assert
        Assert.True(secondCall.Task.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task CheckHealthAsync_ProviderCheckThatThrows_ChangesNoStoredState_D437()
    {
        // Arrange
        DownChannelsGive();
        var secondCall = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = ATransportWhoseChecksThrow(secondCall);
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);
        await provider.CheckAsync(_name, Ct);

        // Act
        await provider.CheckUntilAsync(_name, _ => MovesTheTimeUntil(secondCall.Task), Ct);

        // Assert
        await _doubles.Store.DidNotReceive().SetChannelDownAsync(Arg.Any<ChannelDown>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_SendOfTheLoopWithinProviderCheckAfter_StartsNoProviderCheck_D437()
    {
        // Arrange
        DownChannelsGive();
        _doubles.ClaimsGive(TestChannel.Id, OutboxDispatchDoubles.Claim(OutboxDispatchDoubles.AMessage()));
        var transport = ATransportWhoseCheckGives(null);
        await using var provider = _doubles.Build(
            more: static builder => builder.WithChannelHealthCheck(TestChannel.Id, static o => o.TrafficWindow = TimeSpan.Zero), transports: transport);
        await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Act
        await provider.CheckAsync(_name, Ct);

        // Assert
        await transport.DidNotReceive().CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_ThrownSendOfTheLoopWithinProviderCheckAfter_StartsNoProviderCheck_D437()
    {
        // Arrange
        DownChannelsGive();
        _doubles.ClaimsGive(TestChannel.Id, OutboxDispatchDoubles.Claim(OutboxDispatchDoubles.AMessage()));
        var transport = ATransportWhoseSendThrows();
        await using var provider = _doubles.Build(
            more: static builder => builder.WithChannelHealthCheck(TestChannel.Id, static o => o.TrafficWindow = TimeSpan.Zero), transports: transport);
        await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Act
        await provider.CheckAsync(_name, Ct);

        // Assert
        await transport.DidNotReceive().CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_DueCheckOfTheLoopWithinProviderCheckAfter_StartsNoSecondProviderCheck_D437()
    {
        // Arrange
        DownChannelsGive(DownForErrors(TestChannel.Id));
        ChannelChecksStart();
        var transport = ATransportWhoseCheckGives(new Failure(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);
        _doubles.Time.Advance(TimeSpan.FromMinutes(1));
        await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Act
        await provider.CheckAsync(_name, Ct);

        // Assert
        await transport.Received(1).CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_CheckChannelAsyncWithinProviderCheckAfter_StartsNoProviderCheck_D437()
    {
        // Arrange
        DownChannelsGive();
        var transport = ATransportWhoseCheckGives(null);
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);
        await using (var scope = provider.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredKeyedService<IRegistryCommands>(TenantKey.None).CheckChannelAsync(TestChannel.Id, Ct);
        }

        // Act
        await provider.CheckAsync(_name, Ct);

        // Assert
        await transport.Received(1).CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_PausedChannel_StartsNoProviderCheck_D437()
    {
        // Arrange
        DownChannelsGive(Paused(TestChannel.Id));
        var transport = ATransportWhoseCheckGives(null);
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: transport);

        // Act
        await provider.CheckAsync(_name, Ct);

        // Assert
        await transport.DidNotReceive().CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_ProviderCheckAfterNull_StartsNoProviderCheck_D437()
    {
        // Arrange
        DownChannelsGive();
        var transport = ATransportWhoseCheckGives(null);
        await using var provider = _doubles.Build(
            more: static builder => builder.WithChannelHealthCheck(TestChannel.Id, static o => o.ProviderCheckAfter = null), transports: transport);

        // Act
        await provider.CheckAsync(_name, Ct);

        // Assert
        await transport.DidNotReceive().CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>Makes each mark of the channel change the stored state that the next read of the down channels gives.</summary>
    private void MarksChangeTheStoredState()
    {
        _doubles.Store.SetChannelDownAsync(default!, default).ReturnsForAnyArgs(call =>
        {
            DownChannelsGive(call.Arg<ChannelDown>());
            return ValueTask.FromResult(FailureOr<bool>.ForValue(true));
        });
        _doubles.Store.SetChannelUpAsync(default, default, default, default).ReturnsForAnyArgs(_ =>
        {
            DownChannelsGive();
            return ValueTask.FromResult(FailureOr<bool>.ForValue(true));
        });
    }

    /// <summary>Makes the mark up of the channel change the stored state that the next read gives, and complete <paramref name="markedUp"/>.</summary>
    private void MarkUpChangesTheStoredState(TaskCompletionSource markedUp) =>
        _doubles.Store.SetChannelUpAsync(default, default, default, default).ReturnsForAnyArgs(_ =>
        {
            DownChannelsGive();
            markedUp.TrySetResult();
            return ValueTask.FromResult(FailureOr<bool>.ForValue(true));
        });

    /// <summary>
    /// Moves the fake time 1 minute at each run of the check until the task completes, so the last answer of the provider
    /// gets older than <c>ProviderCheckAfter</c> after the end of a provider check, whenever that end comes.
    /// </summary>
    private bool MovesTheTimeUntil(Task task)
    {
        if (task.IsCompleted)
        {
            return true;
        }

        _doubles.Time.Advance(TimeSpan.FromMinutes(1));
        return false;
    }

    /// <summary>A transport whose first check gives its token to <paramref name="firstCall"/>, and whose checks end only at the cancel of their token.</summary>
    private static ITransport ATransportWhoseChecksWaitForTheirToken(TaskCompletionSource<CancellationToken> firstCall, TaskCompletionSource secondCall)
    {
        var transport = TestTransports.For(TestChannel.Id);
        transport.CheckHealthAsync(default).ReturnsForAnyArgs(
            call =>
            {
                firstCall.TrySetResult(call.Arg<CancellationToken>());
                return new ValueTask<Failure?>(WaitForTheTokenAsync(call.Arg<CancellationToken>()));
            },
            call =>
            {
                secondCall.TrySetResult();
                return new ValueTask<Failure?>(WaitForTheTokenAsync(call.Arg<CancellationToken>()));
            });
        return transport;
    }

    private static async Task<Failure?> WaitForTheTokenAsync(CancellationToken ct)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, ct);
        return null;
    }

    /// <summary>A transport whose checks throw. <paramref name="secondCall"/> completes at the second check.</summary>
    private static ITransport ATransportWhoseChecksThrow(TaskCompletionSource secondCall)
    {
        var transport = TestTransports.For(TestChannel.Id);
        transport.CheckHealthAsync(default).ReturnsForAnyArgs(
            static ValueTask<Failure?> (_) => throw new InvalidOperationException("defective provider"),
            ValueTask<Failure?> (_) =>
            {
                secondCall.TrySetResult();
                throw new InvalidOperationException("defective provider");
            });
        return transport;
    }

    private void ChannelChecksStart() =>
        _doubles.Store.TryStartChannelCheckAsync(default, default, default, default).ReturnsForAnyArgs(ValueTask.FromResult(FailureOr<bool>.ForValue(true)));

    private static ITransport ATransportWhoseSendThrows()
    {
        var transport = TestTransports.For(TestChannel.Id);
        transport.SendAsync(default!, default, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("defective transport"));
        return transport;
    }

    /// <summary>A transport whose checks give the results in turn, and the last result for each later check.</summary>
    private static ITransport ATransportWhoseCheckGives(Failure? health, params Failure?[] then)
    {
        var transport = TestTransports.For(TestChannel.Id);
        transport.CheckHealthAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(health), [.. then.Select(static next => ValueTask.FromResult(next))]);
        return transport;
    }

    /// <summary>A read that gives the down channels of its start only at the end of <paramref name="end"/>, as a read that started before a change.</summary>
    private static ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> AnsweredAtTheEndOf(TaskCompletionSource started, Task end, params ChannelDown[] downChannels)
    {
        started.TrySetResult();
        return new ValueTask<FailureOr<IReadOnlyList<ChannelDown>>>(GiveAtTheEndOfAsync(end, downChannels));
    }

    private static async Task<FailureOr<IReadOnlyList<ChannelDown>>> GiveAtTheEndOfAsync(Task end, ChannelDown[] downChannels)
    {
        await end;
        return downChannels;
    }

    /// <summary>
    /// A transport whose first check gives the result of <paramref name="answer"/>, and whose second check completes
    /// <paramref name="secondCall"/> and never ends. So the second check shows that the first provider check ended, and changes no state.
    /// </summary>
    private static ITransport ATransportWhoseFirstCheckWaitsFor(TaskCompletionSource<Failure?> answer, TaskCompletionSource started, TaskCompletionSource secondCall)
    {
        var transport = TestTransports.For(TestChannel.Id);
        transport.CheckHealthAsync(default).ReturnsForAnyArgs(
            _ =>
            {
                started.TrySetResult();
                return new ValueTask<Failure?>(answer.Task);
            },
            _ =>
            {
                secondCall.TrySetResult();
                return new ValueTask<Failure?>(new TaskCompletionSource<Failure?>().Task);
            });
        return transport;
    }

    private static ITransport ATransportWhoseCheckWaitsFor(TaskCompletionSource<Failure?> answer, TaskCompletionSource started)
    {
        var transport = TestTransports.For(TestChannel.Id);
        transport.CheckHealthAsync(default).ReturnsForAnyArgs(_ =>
        {
            started.TrySetResult();
            return new ValueTask<Failure?>(answer.Task);
        });
        return transport;
    }
}
