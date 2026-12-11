using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.DependencyInjection;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Outbox;
using MsgHatch.Tests.Unit.TestTypes;
using NSubstitute;

namespace MsgHatch.Tests.Unit.Outbox;

/// <summary>
/// The standard logging wrapper tests for <see cref="IOutboxDispatcher"/>. The dispatcher has no factory overload, so
/// the wrapper wraps the real dispatcher, and an outbox dispatch store substitute gives its results. The dispatcher is
/// not a tenant service and logs only counts, so the rows of the tenant and of the address do not apply.
/// </summary>
public sealed class OutboxDispatcherLoggingWrapperUnitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DispatchPendingAsync_Success_ReturnsTheSummaryAndLogsADebugRecordWithItsEventId()
    {
        // Arrange
        var message = TestMessages.AnOutgoingMessage();
        var store = AStore(new ClaimResult<OutgoingMessage>([message], null));
        await using var provider = BuildWith(store);

        // Act
        var summary = await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        var record = Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1314);
        Assert.Equal((new DispatchSummary(1, 1, 0, 0), LogLevel.Debug, "1"), (summary.Value, record.Level, record.GetStructuredStateValue("Claimed")));
        _ = store.Received(1).ClaimDueAsync(TestChannel.Id, 10, TestHost.Start.UtcDateTime, TimeSpan.FromSeconds(60), Ct);
        _ = store.Received(1).RecordTryAsync(
            message, Arg.Is<PublishTry>(t => t.Outcome == PublishOutcome.Succeeded), null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DispatchPendingAsync_TransientError_ReturnsTheSameErrorAndLogsAWarningWithItsEventId()
    {
        // Arrange
        var expected = new Failure(FailureTypes.Unavailable);
        var store = AStore(expected);
        await using var provider = BuildWith(store);

        // Act
        var summary = await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        Assert.Same(expected, summary.Failure);
        Assert.Equal(LogLevel.Warning, Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1315).Level);
        _ = store.Received(1).ClaimDueAsync(TestChannel.Id, 10, TestHost.Start.UtcDateTime, TimeSpan.FromSeconds(60), Ct);
    }

    [Fact]
    public async Task DispatchPendingAsync_PermanentError_LogsAnErrorWithItsEventId()
    {
        // Arrange
        var store = AStore(new Failure(FailureTypes.ValidationFailed));
        await using var provider = BuildWith(store);

        // Act
        await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        Assert.Equal(LogLevel.Error, Assert.Single(provider.LogRecords(), static r => r.Id.Id == 1315).Level);
        _ = store.Received(1).ClaimDueAsync(TestChannel.Id, 10, TestHost.Start.UtcDateTime, TimeSpan.FromSeconds(60), Ct);
    }

    [Fact]
    public async Task RunAsync_CancelledToken_LogsTheStartAndTheStopAtTheInformationLevel()
    {
        // Arrange
        await using var provider = BuildWith(AStore(new ClaimResult<OutgoingMessage>([], null)));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await stop.CancelAsync();

        // Act
        await provider.GetRequiredService<IOutboxDispatcher>().RunAsync(stop.Token);

        // Assert
        Assert.Equal(
            [(LogLevel.Information, 1312), (LogLevel.Information, 1313)],
            provider.LogRecords().Where(static r => r.Id.Id is 1312 or 1313).Select(static r => (r.Level, r.Id.Id)));
    }

    [Fact]
    public async Task AddMsgHatch_EnableLoggingFalse_RegistersNoLoggingWrapperOfTheDispatcher()
    {
        // Arrange
        var store = AStore(new Failure(FailureTypes.Unavailable));
        await using var provider = BuildWith(store, enableLogging: false);

        // Act
        await provider.GetRequiredService<IOutboxDispatcher>().DispatchPendingAsync(10, Ct);

        // Assert
        Assert.DoesNotContain(provider.LogRecords(), static r => r.Id.Id is >= 1312 and <= 1315);
        _ = store.Received(1).ClaimDueAsync(TestChannel.Id, 10, TestHost.Start.UtcDateTime, TimeSpan.FromSeconds(60), Ct);
    }

    private static IOutboxDispatchStore AStore(FailureOr<ClaimResult<OutgoingMessage>> claimed)
    {
        var store = Substitute.For<IOutboxDispatchStore>();
        store.ClaimDueAsync(default, default, default, default, Ct).ReturnsForAnyArgs(ValueTask.FromResult(claimed));
        return store;
    }

    private static ServiceProvider BuildWith(IOutboxDispatchStore store, bool enableLogging = true)
    {
        var services = TestHost.CreateServices();
        services.AddMsgHatch(o => o.EnableLogging = enableLogging)
            .UseOutboxStore(static (_, _) => Substitute.For<IOutboxStore>())
            .UseOutboxDispatchStore(_ => store)
            .UseTransport(static _ => TestTransports.For(TestChannel.Id));
        return services.Build();
    }
}
