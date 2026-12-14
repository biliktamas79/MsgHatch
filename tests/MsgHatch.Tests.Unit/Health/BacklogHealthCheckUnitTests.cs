using Microsoft.Extensions.Diagnostics.HealthChecks;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.Core;
using static MsgHatch.Tests.Unit.TestTypes.HealthReports;

namespace MsgHatch.Tests.Unit.Health;

/// <summary>The outbox backlog check of <c>WithOutboxBacklogHealthCheck</c> (D430, D431, D434, D435), through <see cref="HealthCheckService"/>.</summary>
public sealed class BacklogHealthCheckUnitTests
{
    private const string _name = "msghatch-outbox-backlog";

    private static readonly MessageType _type = new("TestEvent");
    private static readonly MessageType _otherType = new("OtherTestEvent");
    private static readonly TrafficQuery _pending = new() { Status = DeliveryStatus.Pending, IncludeTest = true };

    private readonly OutboxDispatchDoubles _doubles = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<int, HealthStatus> StuckAfterRows => new()
    {
        { 900, HealthStatus.Healthy },
        { 901, HealthStatus.Degraded },
    };

    [Fact]
    public async Task CheckHealthAsync_PendingMessagesOfTwoChannelsAndTheInbox_GivesHealthyWithTheCountAndTheAgeOfEachChannel()
    {
        // Arrange
        CountsGive(
            APendingRow(_type, TestChannel.Id, count: 2, dueSecondsAgo: 3),
            APendingRow(_otherType, TestChannel.Id, count: 1, dueSecondsAgo: 10, test: true),
            APendingRow(_type, TestChannel.SecondId, count: 4, dueSecondsAgo: -60), // due in 60 seconds
            APendingRow(_type, channel: null, count: 7, dueSecondsAgo: 2000));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxBacklogHealthCheck());

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Equal(
            new Dictionary<string, object>
            {
                ["outbox:Second:pending"] = 4,
                ["outbox:Second:oldestDueSeconds"] = 0L,
                ["outbox:Test:pending"] = 3,
                ["outbox:Test:oldestDueSeconds"] = 10L,
            },
            DataOf(entry));
        await _doubles.Store.Received(1).CountAsync(_pending, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_NoPendingMessage_GivesHealthyWithNoData()
    {
        // Arrange
        CountsGive();
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxBacklogHealthCheck());

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Empty(entry.Data);
    }

    [Theory]
    [MemberData(nameof(StuckAfterRows))]
    public async Task CheckHealthAsync_AgeOfTheOldestDueMessage_GivesDegradedOnlyAboveStuckAfter_D435(int dueSecondsAgo, HealthStatus expectedStatus)
    {
        // Arrange
        CountsGive(APendingRow(_type, TestChannel.Id, count: 1, dueSecondsAgo: dueSecondsAgo));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxBacklogHealthCheck());

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(expectedStatus, entry.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_StuckAfterFromTheOptions_GivesDegradedAboveIt()
    {
        // Arrange
        CountsGive(APendingRow(_type, TestChannel.Id, count: 1, dueSecondsAgo: 61));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxBacklogHealthCheck(static o => o.StuckAfter = TimeSpan.FromMinutes(1)));

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Degraded, entry.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_EachCountFailed_GivesDegradedWithTheStateUnknown_D431()
    {
        // Arrange
        CountsGiveInTurn(static _ => CountError(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxBacklogHealthCheck());

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Degraded, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["state"] = "Unknown", ["storeError"] = "Unavailable" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_RunWithinCacheDuration_MakesNoCount_D434()
    {
        // Arrange
        CountsGive();
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxBacklogHealthCheck());
        await provider.CheckAsync(_name, Ct);
        _doubles.Time.Advance(TimeSpan.FromMilliseconds(59_999));

        // Act
        await provider.CheckAsync(_name, Ct);

        // Assert
        await _doubles.Store.Received(1).CountAsync(_pending, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_RunAtTheAgeOfCacheDuration_StartsACountAndGivesTheKeptCountsWithNoWait_D434()
    {
        // Arrange
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CountsGiveInTurn(static _ => Answered(APendingRow(_type, TestChannel.Id, count: 3, dueSecondsAgo: 0)), _ => NeverAnswered(started));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxBacklogHealthCheck());
        await provider.CheckAsync(_name, Ct);
        _doubles.Time.Advance(TimeSpan.FromMinutes(1));

        // Act
        var entry = await provider.CheckAsync(_name, Ct).WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.Equal(new Dictionary<string, object> { ["outbox:Test:pending"] = 3, ["outbox:Test:oldestDueSeconds"] = 0L }, DataOf(entry));
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
    }

    [Fact]
    public async Task CheckHealthAsync_StoreErrorAfterACount_GivesTheKeptCountsWithTheStoreErrorAndTheTimeOfTheCount_D431()
    {
        // Arrange
        CountsGiveInTurn(
            static _ => Answered(APendingRow(_type, TestChannel.Id, count: 3, dueSecondsAgo: 1200)), static _ => CountError(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxBacklogHealthCheck());
        await provider.CheckAsync(_name, Ct);
        _doubles.Time.Advance(TimeSpan.FromMinutes(1));

        // Act
        var entry = await provider.CheckUntilAsync(_name, static entry => entry.Data.ContainsKey("storeError"), Ct);

        // Assert
        Assert.Equal(HealthStatus.Degraded, entry.Status);
        Assert.Equal(
            new Dictionary<string, object>
            {
                ["outbox:Test:pending"] = 3,
                ["outbox:Test:oldestDueSeconds"] = 1200L,
                ["storeError"] = "Unavailable",
                ["countUtc"] = "2030-01-01T00:00:00.0000000Z",
            },
            DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_CountThatDoesNotEndWithin30Seconds_GivesTheKeptCountsWithTheStoreErrorUnavailable_D574()
    {
        // Arrange
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CountsGiveInTurn(static _ => Answered(APendingRow(_type, TestChannel.Id, count: 3, dueSecondsAgo: 0)), _ => NeverAnswered(started));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxBacklogHealthCheck());
        await provider.CheckAsync(_name, Ct);
        _doubles.Time.Advance(TimeSpan.FromMinutes(1));
        await provider.CheckAsync(_name, Ct);
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        _doubles.Time.Advance(TimeSpan.FromSeconds(30));
        var entry = await provider.CheckUntilAsync(_name, static entry => entry.Data.ContainsKey("storeError"), Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Equal(
            new Dictionary<string, object>
            {
                ["outbox:Test:pending"] = 3,
                ["outbox:Test:oldestDueSeconds"] = 0L,
                ["storeError"] = "Unavailable",
                ["countUtc"] = "2030-01-01T00:00:00.0000000Z",
            },
            DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_AbandonedCountThatEndsWithAValue_GivesTheCounts_D574()
    {
        // Arrange
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CountsGiveInTurn(
            static _ => Answered(APendingRow(_type, TestChannel.Id, count: 3, dueSecondsAgo: 0)),
            _ => AnsweredAtTheEndOf(started, end.Task, APendingRow(_type, TestChannel.Id, count: 5, dueSecondsAgo: 0)));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxBacklogHealthCheck());
        await provider.CheckAsync(_name, Ct);
        _doubles.Time.Advance(TimeSpan.FromMinutes(1));
        await provider.CheckAsync(_name, Ct);
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(30));
        await provider.CheckUntilAsync(_name, static entry => entry.Data.ContainsKey("storeError"), Ct);

        // Act
        end.SetResult();
        var entry = await provider.CheckUntilAsync(_name, static entry => !entry.Data.ContainsKey("storeError"), Ct);

        // Assert
        Assert.Equal(new Dictionary<string, object> { ["outbox:Test:pending"] = 5, ["outbox:Test:oldestDueSeconds"] = 90L }, DataOf(entry));
    }

    private void CountsGive(params MessageCount[] rows) => CountsGiveInTurn(_ => Answered(rows));

    /// <summary>Makes the counts give the results in turn, and the last result for each later count.</summary>
    private void CountsGiveInTurn(
        Func<CallInfo, ValueTask<FailureOr<IReadOnlyList<MessageCount>>>> first, params Func<CallInfo, ValueTask<FailureOr<IReadOnlyList<MessageCount>>>>[] then) =>
        _doubles.Store.CountAsync(default!, default).ReturnsForAnyArgs(first, then);

    private static ValueTask<FailureOr<IReadOnlyList<MessageCount>>> Answered(params MessageCount[] rows) =>
        ValueTask.FromResult<FailureOr<IReadOnlyList<MessageCount>>>(rows);

    private static ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountError(FailureType type) =>
        ValueTask.FromResult<FailureOr<IReadOnlyList<MessageCount>>>(new Failure(type));

    private static ValueTask<FailureOr<IReadOnlyList<MessageCount>>> NeverAnswered(TaskCompletionSource started)
    {
        started.TrySetResult();
        return new ValueTask<FailureOr<IReadOnlyList<MessageCount>>>(new TaskCompletionSource<FailureOr<IReadOnlyList<MessageCount>>>().Task);
    }

    /// <summary>A count that gives <paramref name="rows"/> only at the end of <paramref name="end"/>, and completes <paramref name="started"/>.</summary>
    private static ValueTask<FailureOr<IReadOnlyList<MessageCount>>> AnsweredAtTheEndOf(TaskCompletionSource started, Task end, params MessageCount[] rows)
    {
        started.TrySetResult();
        return new ValueTask<FailureOr<IReadOnlyList<MessageCount>>>(GiveAtTheEndOfAsync(end, rows));
    }

    private static async Task<FailureOr<IReadOnlyList<MessageCount>>> GiveAtTheEndOfAsync(Task end, MessageCount[] rows)
    {
        await end;
        return rows;
    }

    private static MessageCount APendingRow(MessageType type, ChannelId? channel, int count, int dueSecondsAgo, bool test = false) =>
        new()
        {
            Type = type,
            Channel = channel,
            Status = DeliveryStatus.Pending,
            Test = test,
            Count = count,
            OldestDueAtUtc = TestHost.Start.UtcDateTime.AddSeconds(-dueSecondsAgo),
        };
}
