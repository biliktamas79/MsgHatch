using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Inbox;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using static MsgHatch.Domain.Tests.Unit.TestTypes.HealthReports;

namespace MsgHatch.Domain.Tests.Unit.Health;

/// <summary>The dispatch check of <c>WithDispatchHealthCheck</c> (D430, D436), through <see cref="HealthCheckService"/>.</summary>
public sealed class DispatchHealthCheckUnitTests
{
    private const string _name = "msghatch-dispatch";

    private readonly OutboxDispatchDoubles _doubles = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CheckHealthAsync_NoLoop_GivesTheFailureStatus()
    {
        // Arrange
        await using var provider = _doubles.Build(more: static builder => builder.WithDispatchHealthCheck(), transports: TestTransports.For(TestChannel.Id));

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Empty(entry.Data);
    }

    [Fact]
    public async Task CheckHealthAsync_TwoOutboxLoopsThatRun_GivesHealthy()
    {
        // Arrange
        await using var provider = _doubles.Build(
            more: static builder => builder.WithDispatchHealthCheck(),
            transports: [TestTransports.For(TestChannel.Id), TestTransports.For(TestChannel.SecondId)]);
        await using var running = new RunningLoop(provider.GetRequiredService<IOutboxDispatcher>().RunAsync);

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["outbox:Test"] = "Running", ["outbox:Second"] = "Running" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_LoopBeforeItsRunAsync_GivesNotRunningAndTheFailureStatus()
    {
        // Arrange
        await using var provider = _doubles.Build(more: static builder => builder.WithDispatchHealthCheck(), transports: TestTransports.For(TestChannel.Id));
        _ = provider.GetRequiredService<IOutboxDispatcher>();

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["outbox:Test"] = "NotRunning" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_LoopAfterTheCancelOfItsToken_GivesNotRunningAndTheFailureStatus()
    {
        // Arrange
        await using var provider = _doubles.Build(more: static builder => builder.WithDispatchHealthCheck(), transports: TestTransports.For(TestChannel.Id));
        await new RunningLoop(provider.GetRequiredService<IOutboxDispatcher>().RunAsync).StopAsync();

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["outbox:Test"] = "NotRunning" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_InboxLoopThatRuns_ShowsAsInbox()
    {
        // Arrange
        var services = TestHost.CreateServices();
        services.AddMsgHatch(static o => o.EnableLogging = false).UseInMemoryStores().WithDispatchHealthCheck();
        await using var provider = services.Build();
        await using var running = new RunningLoop(provider.GetRequiredService<IInboxProcessor>().RunAsync);

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Equal(new Dictionary<string, object> { ["inbox"] = "Running" }, DataOf(entry));
    }

    [Fact]
    public async Task CheckHealthAsync_FailureStatusDegradedAndALoopThatDoesNotRun_GivesDegraded()
    {
        // Arrange
        await using var provider = _doubles.Build(
            more: static builder => builder.WithDispatchHealthCheck(static o => o.FailureStatus = HealthStatus.Degraded),
            transports: TestTransports.For(TestChannel.Id));
        _ = provider.GetRequiredService<IOutboxDispatcher>();

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Degraded, entry.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_LoopThatRunsAfterAFailedClaim_GivesHealthy()
    {
        // Arrange
        _doubles.ClaimsGive(TestChannel.Id, new Error(Errors.Unavailable));
        await using var provider = _doubles.Build(more: static builder => builder.WithDispatchHealthCheck(), transports: TestTransports.For(TestChannel.Id));
        await using var running = new RunningLoop(provider.GetRequiredService<IOutboxDispatcher>().RunAsync);
        await _doubles.NextClaimAsync();

        // Act
        var entry = await provider.CheckAsync(_name, Ct);

        // Assert
        Assert.Equal(HealthStatus.Healthy, entry.Status);
    }
}
