using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static MsgHatch.Tests.Unit.TestTypes.HealthReports;

namespace MsgHatch.Tests.Unit.Health;

/// <summary>
/// The inbox store check and the outbox store check of <c>WithInboxStoreHealthCheck</c> and <c>WithOutboxStoreHealthCheck</c>
/// (D430, D431, D434, D441), through <see cref="HealthCheckService"/>.
/// </summary>
public sealed class StoreHealthCheckUnitTests
{
    private const string _outbox = "msghatch-outbox-store";
    private const string _inbox = "msghatch-inbox-store";

    private static readonly TenantKey _t1 = TenantKey.For(new TenantId("t1"));
    private static readonly TenantKey _t2 = TenantKey.For(new TenantId("t2"));

    private readonly OutboxDispatchDoubles _doubles = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<int, int> TrafficWindowRows => new()
    {
        { 59_999, 0 },
        { 60_000, 1 },
    };

    public static TheoryData<int, int> CacheDurationRows => new()
    {
        { 4_999, 1 },
        { 5_000, 2 },
    };

    [Fact]
    public async Task CheckHealthAsync_NoClaimAndAStoreThatAnswers_GivesHealthyWithOneStorage()
    {
        // Arrange
        StoreCheckGives(null);
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck());

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["storages"] = 1 }, DataOf(entry));
        await _doubles.Store.Received(1).CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_StoreError_GivesTheFailureStatusWithTheErrorNameAndTheCounts_D431()
    {
        // Arrange
        StoreCheckGives(new Failure(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck());

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["storages"] = 1, ["failedStorages"] = 1, ["error"] = "Unavailable" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_StoreThrows_GivesTheFailureStatusWithExceptionAndNoExceptionInTheResult_D433()
    {
        // Arrange
        _doubles.Store.CheckHealthAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("secret@example.com"));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck());

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal((HealthStatus.Unhealthy, (Exception?)null), (entry.Status, entry.Exception));
        Assert.Equal(new Dictionary<string, object> { ["error"] = "Exception" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_FailureStatusDegradedAndAStoreError_GivesDegraded()
    {
        // Arrange
        StoreCheckGives(new Failure(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck(static o => o.FailureStatus = HealthStatus.Degraded));

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal(HealthStatus.Degraded, entry.Status);
    }

    [Theory]
    [MemberData(nameof(TrafficWindowRows))]
    public async Task CheckHealthAsync_SuccessfulClaim_CallsTheStoreOnlyAtTheAgeOfTrafficWindow_D434(int claimAgeMilliseconds, int expectedStoreCalls)
    {
        // Arrange
        StoreCheckGives(null);
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck(), transports: TestTransports.For(TestChannel.Id));
        await AClaimOfTheLoopAsync(provider);
        _doubles.Time.Advance(TimeSpan.FromMilliseconds(claimAgeMilliseconds));

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        await _doubles.Store.Received(expectedStoreCalls).CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_TrafficWindowZero_CallsTheStoreAfterAClaimOfTheSameTime_D434()
    {
        // Arrange
        StoreCheckGives(null);
        await using var provider = _doubles.Build(
            more: static builder => builder.WithOutboxStoreHealthCheck(static o => o.TrafficWindow = TimeSpan.Zero), transports: TestTransports.For(TestChannel.Id));
        await AClaimOfTheLoopAsync(provider);

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal(new Dictionary<string, object> { ["storages"] = 1 }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_FailedLastClaimAndAStoreThatAnswers_GivesDegradedWithTheClaimError_D431()
    {
        // Arrange
        StoreCheckGives(null);
        _doubles.ClaimsGive(TestChannel.Id, new Failure(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck(), transports: TestTransports.For(TestChannel.Id));
        await AClaimOfTheLoopAsync(provider);

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal(HealthStatus.Degraded, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["claimError"] = "Unavailable" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_FailedLastClaimAndAStoreError_GivesTheFailureStatusWithTheStoreError()
    {
        // Arrange
        StoreCheckGives(new Failure(FailureTypes.Unavailable));
        _doubles.ClaimsGive(TestChannel.Id, new Failure(FailureTypes.RateLimited));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck(), transports: TestTransports.For(TestChannel.Id));
        await AClaimOfTheLoopAsync(provider);

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["storages"] = 1, ["failedStorages"] = 1, ["error"] = "Unavailable" }, DataOf(entry));
    }

    [Theory]
    [MemberData(nameof(CacheDurationRows))]
    public async Task CheckHealthAsync_SecondRun_CallsTheStoreAgainOnlyAtTheAgeOfCacheDuration_D434(int secondRunAfterMilliseconds, int expectedStoreCalls)
    {
        // Arrange
        StoreCheckGives(null);
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck());
        await provider.CheckAsync(_outbox, Ct);
        _doubles.Time.Advance(TimeSpan.FromMilliseconds(secondRunAfterMilliseconds));

        // Act
        await provider.CheckAsync(_outbox, Ct);

        // Assert
        await _doubles.Store.Received(expectedStoreCalls).CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_SecondRunAfterAStoreError_GivesTheKeptErrorWithNoStoreCall_D434()
    {
        // Arrange
        StoreCheckGives(new Failure(FailureTypes.Unavailable));
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck());
        await provider.CheckAsync(_outbox, Ct);

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        await _doubles.Store.Received(1).CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_TwoRunsDuringARefresh_MakeOneStoreCall_D434()
    {
        // Arrange
        var answer = new TaskCompletionSource<Failure?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = StoreCheckWaitsFor(answer);
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck());
        var first = provider.CheckAsync(_outbox, Ct);
        await started.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        var second = provider.CheckAsync(_outbox, Ct);
        answer.SetResult(null);

        // Act
        var entries = await Task.WhenAll(first, second);

        // Assert
        Assert.Equal([HealthStatus.Healthy, HealthStatus.Healthy], entries.Select(static entry => entry.Status));
        await _doubles.Store.Received(1).CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_CancelOfARunDuringTheRefresh_GivesTheResultToTheNextRun_D434()
    {
        // Arrange
        var answer = new TaskCompletionSource<Failure?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = StoreCheckWaitsFor(answer);
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck());
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var first = provider.CheckAsync(_outbox, cancelled.Token);
        await started.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        var second = provider.CheckAsync(_outbox, Ct);
        answer.SetResult(null);

        // Act
        var entry = await second;

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_StoreThatDoesNotAnswerWithinTheTimeout_GivesUnhealthyWithNoData_D431()
    {
        // Arrange
        _ = StoreCheckWaitsFor(new TaskCompletionSource<Failure?>());
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck(static o => o.Timeout = TimeSpan.FromMilliseconds(1)));

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct).WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Empty(entry.Data);
    }

    [Fact]
    public async Task CheckHealthAsync_StoreCallThatDoesNotEndWithin30Seconds_GivesTheFailureStatusWithUnavailable_D574()
    {
        // Arrange
        var started = StoreCheckWaitsFor(new TaskCompletionSource<Failure?>());
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck());
        var run = provider.CheckAsync(_outbox, Ct);
        await started.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        _doubles.Time.Advance(TimeSpan.FromSeconds(30));
        var entry = await run.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["error"] = "Unavailable" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_StoreCallThatEndsAt29Seconds_GivesItsResult_D574()
    {
        // Arrange
        var answer = new TaskCompletionSource<Failure?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = StoreCheckWaitsFor(answer);
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck());
        var run = provider.CheckAsync(_outbox, Ct);
        await started.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(29));

        // Act
        answer.SetResult(null);
        var entry = await run.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["storages"] = 1 }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_RunAfterCacheDurationWhileTheAbandonedCallRuns_MakesNoSecondStoreCall_D574()
    {
        // Arrange
        var started = StoreCheckWaitsFor(new TaskCompletionSource<Failure?>());
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck());
        var first = provider.CheckAsync(_outbox, Ct);
        await started.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(30));
        await first.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(5));

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct).WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.Equal(new Dictionary<string, object> { ["error"] = "Unavailable" }, DataOf(entry));
        await _doubles.Store.Received(1).CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_RunAfterTheEndOfTheAbandonedCallAndCacheDuration_StartsANewStoreCall_D574()
    {
        // Arrange
        var answer = new TaskCompletionSource<Failure?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = StoreCheckWaitsFor(answer);
        await using var provider = _doubles.Build(more: static builder => builder.WithOutboxStoreHealthCheck());
        var first = provider.CheckAsync(_outbox, Ct);
        await started.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(30));
        await first.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);
        answer.SetResult(null);
        await provider.CheckUntilAsync(_outbox, static entry => entry.Status == HealthStatus.Healthy, Ct);
        _doubles.Time.Advance(TimeSpan.FromSeconds(5));

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal(new Dictionary<string, object> { ["storages"] = 1 }, DataOf(entry));
        await _doubles.Store.Received(2).CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_InboxStoreCheckAndAClaimOfTheOutboxLoop_CallsTheInboxStore()
    {
        // Arrange
        var inbox = Substitute.For<IEachInboxRole>();
        inbox.CheckHealthAsync(Arg.Any<CancellationToken>()).Returns(ValueTask.FromResult<Failure?>(null));
        await using var provider = _doubles.Build(
            more: builder => builder
                .UseInboxStore(static (_, _) => Substitute.For<IInboxStore>())
                .UseInboxDispatchStore(_ => inbox)
                .WithInboxStoreHealthCheck(),
            transports: TestTransports.For(TestChannel.Id));
        await AClaimOfTheLoopAsync(provider);

        // Act
        var entry = await provider.CheckAsync(_inbox, Ct);

        // Assert
        Assert.Equal(new Dictionary<string, object> { ["storages"] = 1 }, DataOf(entry));
        await inbox.Received(1).CheckHealthAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckHealthAsync_StoreForEachTenantThatAnswersInEachStorage_GivesHealthyWithTheStorageCount_D441()
    {
        // Arrange
        var stores = new TenantTestStores(more: static builder => builder.WithOutboxStoreHealthCheck());
        await using var provider = stores.Provider;
        stores.Listed.UnionWith([_t1.Tenant!.Value, _t2.Tenant!.Value]);

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["storages"] = 3 }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_FailedTenantStorage_GivesDegradedWithTheCounts_D431()
    {
        // Arrange
        var stores = new TenantTestStores(more: static builder => builder.WithOutboxStoreHealthCheck());
        await using var provider = stores.Provider;
        stores.Listed.UnionWith([_t1.Tenant!.Value, _t2.Tenant!.Value]);
        stores.OutboxDispatchStores[_t1] = AStoreWhoseCheckGives(new Failure(FailureTypes.Unavailable));

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal(HealthStatus.Degraded, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["storages"] = 3, ["failedStorages"] = 1, ["error"] = "Unavailable" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_FailedSystemStorageWithTenantStorages_GivesTheFailureStatus_D431()
    {
        // Arrange
        var stores = new TenantTestStores(more: static builder => builder.WithOutboxStoreHealthCheck());
        await using var provider = stores.Provider;
        stores.Listed.UnionWith([_t1.Tenant!.Value, _t2.Tenant!.Value]);
        stores.OutboxDispatchStores[TenantKey.None] = AStoreWhoseCheckGives(new Failure(FailureTypes.Unavailable));

        // Act
        var entry = await provider.CheckAsync(_outbox, Ct);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["storages"] = 3, ["failedStorages"] = 1, ["error"] = "Unavailable" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_TenantSourceFails_GivesTheFailureStatus_D431()
    {
        // Arrange
        var stores = new TenantTestStores(more: static builder => builder.WithInboxStoreHealthCheck());
        await using var provider = stores.Provider;
        stores.TenantsError = new Failure(FailureTypes.RateLimited);

        // Act
        var entry = await provider.CheckAsync(_inbox, Ct);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["storages"] = 1, ["failedStorages"] = 0, ["error"] = "RateLimited" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_StoreForEachTenantThatDoesNotEndWithin30Seconds_GivesTheFailureStatusWithUnavailable_D574()
    {
        // Arrange
        var stores = new TenantTestStores(more: static builder => builder.WithOutboxStoreHealthCheck());
        await using var provider = stores.Provider;
        stores.Listed.UnionWith([_t1.Tenant!.Value, _t2.Tenant!.Value]);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        stores.OutboxDispatchStores[_t2] = AStoreWhoseCheckNeverEnds(started);
        var run = provider.CheckAsync(_outbox, Ct);
        await started.Task.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Act
        stores.Time.Advance(TimeSpan.FromSeconds(30));
        var entry = await run.WaitAsync(TestHost.HangGuard, TimeProvider.System, Ct);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["error"] = "Unavailable" }, DataOf(entry));
    }

    private void StoreCheckGives(Failure? error) =>
        _doubles.Store.CheckHealthAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(error));

    /// <summary>Makes the store check wait for <paramref name="answer"/> or for the cancel of its token, and gives the start of the first store check.</summary>
    private Task StoreCheckWaitsFor(TaskCompletionSource<Failure?> answer)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _doubles.Store.CheckHealthAsync(default).ReturnsForAnyArgs(call =>
        {
            started.TrySetResult();
            return new ValueTask<Failure?>(answer.Task.WaitAsync(call.Arg<CancellationToken>()));
        });
        return started.Task;
    }

    private static IEachOutboxRole AStoreWhoseCheckGives(Failure? error)
    {
        var store = Substitute.For<IEachOutboxRole>();
        store.CheckHealthAsync(default).ReturnsForAnyArgs(ValueTask.FromResult(error));
        return store;
    }

    /// <summary>A store whose checks never end, as a hung store that ignores its token, and complete <paramref name="started"/>.</summary>
    private static IEachOutboxRole AStoreWhoseCheckNeverEnds(TaskCompletionSource started)
    {
        var store = Substitute.For<IEachOutboxRole>();
        store.CheckHealthAsync(default).ReturnsForAnyArgs(_ =>
        {
            started.TrySetResult();
            return new ValueTask<Failure?>(new TaskCompletionSource<Failure?>().Task);
        });
        return store;
    }

    /// <summary>Runs the outbox loop until its first claim, and stops it, so its last claim is in place.</summary>
    private async Task AClaimOfTheLoopAsync(ServiceProvider provider)
    {
        var running = new RunningLoop(provider.GetRequiredService<IOutboxDispatcher>().RunAsync);
        await _doubles.NextClaimAsync();
        await running.DisposeAsync();
    }
}
