using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Outbox;
using MsgHatch.Domain.Routing;
using MsgHatch.Tests.Unit.TestTypes;
using MsgHatch.Domain.Traffic;
using NSubstitute;
using static MsgHatch.Tests.Unit.TestTypes.TrafficMessages;
using static MsgHatch.Tests.Unit.TestTypes.TrafficMonitorHost;

namespace MsgHatch.Tests.Unit.Traffic;

/// <summary>
/// The counts of the traffic wrappers in the closed seconds of the monitor (D343, D344), with the fake clock: a second
/// closes two seconds after its start, the second of a tenant has all its rows, and the second of a company only the
/// outgoing rows of its company.
/// </summary>
public sealed partial class TrafficMonitorUnitTests
{
    private const int _counts = 10_000;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WatchAsync_CountsOfOneSecond_GivesTheirSumInTheSecondTwoSecondsLater(bool enableLogging)
    {
        // Arrange
        await using var host = Start(enableLogging);
        await using var watch = host.Watch("north");
        await host.CompleteAsync(AReceivedMessage(type: "A"));
        await host.CompleteAsync(AReceivedMessage(type: "A"));
        await host.FailAsync(AReceivedMessage(type: "A"));
        await host.RecordTryAsync(AnOutgoingMessage(type: "A"));
        await host.RecordTryAsync(AnOutgoingMessage(type: "A", flags: MessageFlags.Test), PublishOutcome.Suppressed);

        // Act
        var seconds = await host.AdvanceAsync(watch, 2);

        // Assert
        Assert.Equal([SecondUtc(-1), SecondUtc(0)], seconds.Select(static second => second.SecondUtc));
        Assert.Equal(("north", (string?)null), (seconds[1].Tenant, seconds[1].Company));
        Assert.Equal([new ReceivedTraffic { MessageType = "A", Test = false, Processed = 2, FailedTries = 1 }], seconds[1].Received);
        Assert.Equal(
            [
                new OutgoingTraffic { MessageType = "A", Channel = "Test", Outcome = PublishOutcome.Succeeded, Test = false, Tries = 1 },
                new OutgoingTraffic { MessageType = "A", Channel = "Test", Outcome = PublishOutcome.Suppressed, Test = true, Tries = 1 },
            ],
            seconds[1].Outgoing);
    }

    [Fact]
    public async Task WatchAsync_CountsJustBeforeAndJustAfterTheEndOfASecond_GivesEachCountToItsOwnSecond()
    {
        // Arrange
        await using var host = Start();
        await using var watch = host.Watch("north");
        var first = watch.NextSecondAsync();
        host.Time.Advance(TimeSpan.FromMilliseconds(999));
        await host.RecordTryAsync(AnOutgoingMessage(type: "A"));
        host.Time.Advance(TimeSpan.FromMilliseconds(2));
        await first;
        await host.RecordTryAsync(AnOutgoingMessage(type: "B"));

        // Act
        var seconds = await host.AdvanceAsync(watch, 2);

        // Assert
        Assert.Equal(["A"], seconds[0].Outgoing.Select(static row => row.MessageType));
        Assert.Equal(["B"], seconds[1].Outgoing.Select(static row => row.MessageType));
    }

    [Fact]
    public async Task WatchAsync_ErrorOfTheOutboxStore_CountsNoTry()
    {
        // Arrange
        var outbox = Substitute.For<IOutboxDispatchStore>();
        outbox.RecordTryAsync(default!, default!, default, Ct).ReturnsForAnyArgs(new Failure(FailureTypes.Unavailable));
        await using var host = Start(outbox: outbox);
        await using var watch = host.Watch("north");
        await host.RecordTryAsync(AnOutgoingMessage());

        // Act
        var seconds = await host.AdvanceAsync(watch, 2);

        // Assert
        Assert.Empty(seconds[1].Outgoing);
    }

    [Fact]
    public async Task WatchAsync_TenantNorth_GetsNoRowsOfSouth()
    {
        // Arrange
        await using var host = Start();
        await using var watch = host.Watch("north");
        await host.RecordTryAsync(AnOutgoingMessage(tenant: "north", type: "A"));
        await host.RecordTryAsync(AnOutgoingMessage(tenant: "south", type: "B"));
        await host.CompleteAsync(AReceivedMessage(tenant: "south", type: "C"));

        // Act
        var seconds = await host.AdvanceAsync(watch, 2);

        // Assert
        Assert.Equal(["A"], seconds[1].Outgoing.Select(static row => row.MessageType));
        Assert.Empty(seconds[1].Received);
    }

    [Fact]
    public async Task WatchAsync_CompanyOfNorth_GetsOnlyTheOutgoingRowsOfItsCompanyTarget()
    {
        // Arrange
        await using var host = Start();
        await using var watch = host.Watch("north", "100");
        await host.CompleteAsync(AReceivedMessage(tenant: "north", type: "R"));
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "100", type: "A"));
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Company, "200", type: "C"));
        await host.RecordTryAsync(AnOutgoingMessage("south", DeliveryTargetKind.Company, "100", type: "F"));
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.Tenant, "north", type: "D"));
        await host.RecordTryAsync(AnOutgoingMessage("north", DeliveryTargetKind.User, "u1", type: "E"));

        // Act
        var seconds = await host.AdvanceAsync(watch, 2);

        // Assert
        Assert.Equal(("north", "100"), (seconds[1].Tenant, seconds[1].Company));
        Assert.Equal(["A"], seconds[1].Outgoing.Select(static row => row.MessageType));
        Assert.Empty(seconds[1].Received);
    }

    [Fact]
    public async Task RecordTryAsync_KeyWithACounterInItsSecond_AllocatesNoMoreThanACallWithNoCount()
    {
        // Arrange
        var inner = new NoOpOutboxDispatchStore();
        await using var host = Start(outbox: inner);
        await using var watch = host.Watch("north");
        var message = AnOutgoingMessage();
        var publishTry = ATry(message);
        var outbox = host.Outbox;
        await outbox.RecordTryAsync(message, publishTry, null, Ct);
        inner.Failure = _storeError;
        var callsWithNoCount = await AllocatedBytesOfCallsAsync(() => outbox.RecordTryAsync(message, publishTry, null, Ct));
        inner.Failure = null;

        // Act
        var callsWithACount = await AllocatedBytesOfCallsAsync(() => outbox.RecordTryAsync(message, publishTry, null, Ct));

        // Assert
        Assert.InRange(callsWithACount - callsWithNoCount, -_counts + 1, _counts - 1);
        Assert.Equal(_counts + 1, Assert.Single((await host.AdvanceAsync(watch, 2))[1].Outgoing).Tries);
    }

    [Fact]
    public async Task CompleteAsync_KeyWithACounterInItsSecond_AllocatesNoMoreThanACallWithNoCount()
    {
        // Arrange
        var inner = new NoOpInboxDispatchStore();
        await using var host = Start(inbox: inner);
        await using var watch = host.Watch("north");
        var message = AReceivedMessage();
        var inbox = host.Inbox;
        await inbox.CompleteAsync(message, TestHost.Start.UtcDateTime, Ct);
        inner.Failure = _storeError;
        var callsWithNoCount = await AllocatedBytesOfCallsAsync(() => inbox.CompleteAsync(message, TestHost.Start.UtcDateTime, Ct));
        inner.Failure = null;

        // Act
        var callsWithACount = await AllocatedBytesOfCallsAsync(() => inbox.CompleteAsync(message, TestHost.Start.UtcDateTime, Ct));

        // Assert
        Assert.InRange(callsWithACount - callsWithNoCount, -_counts + 1, _counts - 1);
        Assert.Equal(_counts + 1, Assert.Single((await host.AdvanceAsync(watch, 2))[1].Received).Processed);
    }

    private static readonly Failure _storeError = new(FailureTypes.Unavailable);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The bytes that <see cref="_counts"/> calls of a traffic wrapper allocate on this thread, with a watch open. A test
    /// compares the calls that count with the calls that count nothing, because a Debug build makes the state machine of an
    /// async method a class, which each call allocates. A difference of less than one byte for each call means that a
    /// count allocates nothing, because the smallest object has 24 bytes. The JIT and the line counter of the coverage tool
    /// can allocate some bytes one time.
    /// </summary>
    private static async Task<long> AllocatedBytesOfCallsAsync(Func<ValueTask<Failure?>> call)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < _counts; index++)
        {
            await call();
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
