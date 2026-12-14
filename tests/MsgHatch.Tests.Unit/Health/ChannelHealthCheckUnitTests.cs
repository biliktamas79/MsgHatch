using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Outbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.Core;
using static MsgHatch.Tests.Unit.TestTypes.HealthReports;

namespace MsgHatch.Tests.Unit.Health;

/// <summary>The check of one channel of <c>WithChannelHealthCheck</c> (D430, D431, D434), through <see cref="HealthCheckService"/>.</summary>
public sealed partial class ChannelHealthCheckUnitTests
{
    private const string _name = "msghatch-channel-Test";
    private const string _start = "2030-01-01T00:00:00.0000000Z";

    private readonly OutboxDispatchDoubles _doubles = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<int, string> TrafficWindowRows => new()
    {
        { 59_999, "Errors" },
        { 60_000, "Up" },
    };

    [Fact]
    public async Task CheckHealthAsync_ChannelThatIsUp_GivesHealthy()
    {
        // Arrange
        DownChannelsGive();
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id));

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["state"] = "Up" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_AnotherChannelIsDown_GivesUp()
    {
        // Arrange
        DownChannelsGive(DownForErrors(TestChannel.SecondId));
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id));

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(new Dictionary<string, object> { ["state"] = "Up" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_ChannelDownForErrors_GivesDegradedWithTheErrorAndTheStart_D431()
    {
        // Arrange
        DownChannelsGive(DownForErrors(TestChannel.Id));
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id));

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Degraded, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["state"] = "Errors", ["error"] = "Unavailable", ["sinceUtc"] = _start }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_DownStatusUnhealthyAndAChannelDownForErrors_GivesUnhealthy_D431()
    {
        // Arrange
        DownChannelsGive(DownForErrors(TestChannel.Id));
        await using var provider = _doubles.Build(
            more: static builder => builder.WithChannelHealthCheck(TestChannel.Id, static o => o.DownStatus = HealthStatus.Unhealthy));

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_DownStatusUnhealthyAndAPausedChannel_GivesDegradedWithNoNote_D433()
    {
        // Arrange
        DownChannelsGive(Paused(TestChannel.Id));
        await using var provider = _doubles.Build(
            more: static builder => builder.WithChannelHealthCheck(TestChannel.Id, static o => o.DownStatus = HealthStatus.Unhealthy));

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Degraded, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["state"] = "Operator", ["sinceUtc"] = _start }, DataOf(entry));
    }

    [Theory]
    [MemberData(nameof(TrafficWindowRows))]
    public async Task CheckHealthAsync_ClaimOfTheLoopThatGaveADownState_GivesItsStateOnlyWithinTrafficWindow_D434(int claimAgeMilliseconds, string expectedState)
    {
        // Arrange
        DownChannelsGive();
        _doubles.ClaimsGive(TestChannel.Id, OutboxDispatchDoubles.ClaimDown(DownForErrors(TestChannel.Id)));
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: TestTransports.For(TestChannel.Id));
        await AClaimOfTheLoopAsync(provider);
        _doubles.Time.Advance(TimeSpan.FromMilliseconds(claimAgeMilliseconds));

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(expectedState, entry.Data["state"]);
    }

    [Fact]
    public async Task CheckHealthAsync_FailedClaimOfTheLoop_GivesTheStoredState_D434()
    {
        // Arrange
        DownChannelsGive();
        _doubles.ClaimsGive(TestChannel.Id, new Failure(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id), transports: TestTransports.For(TestChannel.Id));
        await AClaimOfTheLoopAsync(provider);
        DownChannelsGive(Paused(TestChannel.Id));

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal("Operator", entry.Data["state"]);
    }

    [Fact]
    public async Task CheckHealthAsync_EachReadFailed_GivesDegradedWithTheStateUnknown_D431()
    {
        // Arrange
        DownChannelsGiveInTurn(static _ => ReadError(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id));

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Degraded, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["state"] = "Unknown", ["storeError"] = "Unavailable" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_StoreErrorAfterARead_GivesTheKeptStateWithTheStoreErrorAndTheTimeOfTheRead_D431()
    {
        // Arrange
        DownChannelsGiveInTurn(static _ => Answered(DownForErrors(TestChannel.Id)), static _ => ReadError(FailureTypes.RateLimited));
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id));
        await provider.CheckAsync(_name, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(5));

        // Act
        var entry = await provider.CheckUntilAsync(_name, static entry => entry.Data.ContainsKey("storeError"), Ct);

        // Assert
        Assert.Equal(HealthStatus.Degraded, entry.Status);
        Assert.Equal(
            new Dictionary<string, object>
            {
                ["state"] = "Errors", ["error"] = "Unavailable", ["sinceUtc"] = _start, ["storeError"] = "RateLimited", ["stateReadUtc"] = _start,
            },
            DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_RunWithinCacheDuration_ReadsNoState_D434()
    {
        // Arrange
        DownChannelsGive();
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id));
        await provider.CheckAsync(_name, Ct);
        _doubles.Time.Advance(TimeSpan.FromMilliseconds(4_999));

        // Act
        await provider.CheckAsync(_name, Ct);

        // Assert
        await _doubles.Store.Received(1).GetDownChannelsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_RunAtTheAgeOfCacheDuration_StartsAReadAndGivesTheKeptStateWithNoWait_D434()
    {
        // Arrange
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        DownChannelsGiveInTurn(static _ => Answered(), _ => NeverAnswered(started));
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id));
        await provider.CheckAsync(_name, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(5));

        // Act
        var entry = await provider.CheckAsync(_name, Ct).WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.Equal(new Dictionary<string, object> { ["state"] = "Up" }, DataOf(entry));
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
    }

    [Fact]
    public async Task CheckHealthAsync_StateReadThatDoesNotEndWithin30Seconds_GivesTheKeptStateWithTheStoreErrorUnavailable_D574()
    {
        // Arrange
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        DownChannelsGiveInTurn(static _ => Answered(), _ => NeverAnswered(started));
        await using var provider = _doubles.Build(more: static builder => builder.WithChannelHealthCheck(TestChannel.Id));
        await provider.CheckAsync(_name, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(5));
        await provider.CheckAsync(_name, Ct);
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        _doubles.Time.Advance(TimeSpan.FromSeconds(30));
        var entry = await provider.CheckUntilAsync(_name, static entry => entry.Data.ContainsKey("storeError"), Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["state"] = "Up", ["storeError"] = "Unavailable", ["stateReadUtc"] = _start }, DataOf(entry));
    }

    private void DownChannelsGive(params ChannelDown[] downChannels) => DownChannelsGiveInTurn(_ => Answered(downChannels));

    /// <summary>Makes the reads of the down channels give the results in turn, and the last result for each later read.</summary>
    private void DownChannelsGiveInTurn(
        Func<CallInfo, ValueTask<FailureOr<IReadOnlyList<ChannelDown>>>> first, params Func<CallInfo, ValueTask<FailureOr<IReadOnlyList<ChannelDown>>>>[] then) =>
        _doubles.Store.GetDownChannelsAsync(default).ReturnsForAnyArgs(first, then);

    private static ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> Answered(params ChannelDown[] downChannels) =>
        ValueTask.FromResult<FailureOr<IReadOnlyList<ChannelDown>>>(downChannels);

    private static ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> ReadError(FailureType type) =>
        ValueTask.FromResult<FailureOr<IReadOnlyList<ChannelDown>>>(new Failure(type));

    private static ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> NeverAnswered(TaskCompletionSource started)
    {
        started.TrySetResult();
        return new ValueTask<FailureOr<IReadOnlyList<ChannelDown>>>(new TaskCompletionSource<FailureOr<IReadOnlyList<ChannelDown>>>().Task);
    }

    private static ChannelDown DownForErrors(ChannelId channel) =>
        new()
        {
            Channel = channel,
            Reason = ChannelDownReason.Errors,
            SinceUtc = TestHost.Start.UtcDateTime,
            NextCheckAtUtc = TestHost.Start.UtcDateTime.AddMinutes(1),
            ErrorCode = FailureTypes.Unavailable.Code,
            ErrorName = FailureTypes.Unavailable.Name,
            Note = null,
        };

    private static ChannelDown Paused(ChannelId channel) =>
        new()
        {
            Channel = channel,
            Reason = ChannelDownReason.Operator,
            SinceUtc = TestHost.Start.UtcDateTime,
            NextCheckAtUtc = null,
            ErrorCode = null,
            ErrorName = null,
            Note = "secret@example.com",
        };

    /// <summary>Runs the outbox loop until its first claim, and stops it, so its last claim is in place.</summary>
    private async Task AClaimOfTheLoopAsync(ServiceProvider provider)
    {
        var running = new RunningLoop(provider.GetRequiredService<IOutboxDispatcher>().RunAsync);
        await _doubles.NextClaimAsync();
        await running.DisposeAsync();
    }
}
