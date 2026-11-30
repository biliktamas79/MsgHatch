using ExampleApp.Traffic;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using static ExampleApp.Tests.Unit.TestTypes.TrafficMessages;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>The counts of each second of the traffic counter (D337): the second of each count, the reset, and no allocation.</summary>
public sealed class TrafficCounterUnitTests
{
    private const int _counts = 10_000;
    private static readonly long _second = TestHost.Start.ToUnixTimeSeconds();
    private readonly FakeTimeProvider _time = new(TestHost.Start);

    [Fact]
    public void Take_CountsJustBeforeAndJustAfterTheEndOfASecond_GivesEachCountToItsOwnSecond()
    {
        // Arrange
        var counter = new TrafficCounter(_time);
        _time.Advance(TimeSpan.FromMilliseconds(999));
        counter.AddTry(AnOutgoingMessage(type: "A"), PublishOutcome.Succeeded);
        _time.Advance(TimeSpan.FromMilliseconds(2));
        counter.AddTry(AnOutgoingMessage(type: "B"), PublishOutcome.Succeeded);

        // Act
        var seconds = (counter.Take(_second), counter.Take(_second + 1));

        // Assert
        Assert.Equal(["A"], TypesOf(seconds.Item1));
        Assert.Equal(["B"], TypesOf(seconds.Item2));
    }

    [Fact]
    public void Take_SecondTakeOfTheSameSecond_GivesNoCount()
    {
        // Arrange
        var counter = new TrafficCounter(_time);
        counter.AddProcessed(AReceivedMessage());
        counter.Take(_second);

        // Act
        var second = counter.Take(_second);

        // Assert
        Assert.Same(TrafficSnapshot.Empty, second);
    }

    [Fact]
    public void Take_BucketServesASecondSixteenSecondsLater_GivesOnlyTheCountsOfThatSecond()
    {
        // Arrange
        var counter = new TrafficCounter(_time);
        counter.AddTry(AnOutgoingMessage(type: "A"), PublishOutcome.Succeeded);
        counter.Take(_second);
        _time.Advance(TimeSpan.FromSeconds(TrafficCounter.BucketCount));
        counter.AddTry(AnOutgoingMessage(type: "A"), PublishOutcome.Succeeded);

        // Act
        var later = counter.Take(_second + TrafficCounter.BucketCount);

        // Assert
        Assert.Equal(1, Assert.Single(later.Tries).Tries);
    }

    [Fact]
    public void AddTry_KeyWithACounterInItsSecond_AllocatesNothingForEachCount()
    {
        // Arrange
        var counter = new TrafficCounter(_time);
        var message = AnOutgoingMessage();
        counter.AddTry(message, PublishOutcome.Succeeded);

        // Act
        var allocated = AllocatedBytesOfCounts(() => counter.AddTry(message, PublishOutcome.Succeeded));

        // Assert
        Assert.InRange(allocated, 0, _counts - 1);
        Assert.Equal(_counts + 1, Assert.Single(counter.Take(_second).Tries).Tries);
    }

    [Fact]
    public void AddProcessed_KeyWithACounterInItsSecond_AllocatesNothingForEachCount()
    {
        // Arrange
        var counter = new TrafficCounter(_time);
        var message = AReceivedMessage();
        counter.AddProcessed(message);

        // Act
        var allocated = AllocatedBytesOfCounts(() => counter.AddProcessed(message));

        // Assert
        Assert.InRange(allocated, 0, _counts - 1);
        Assert.Equal(_counts + 1, Assert.Single(counter.Take(_second).Received).Processed);
    }

    /// <summary>
    /// The bytes that <see cref="_counts"/> counts allocate on this thread. Less than one byte for each count means no
    /// allocation for each count, because the smallest object has 24 bytes. The JIT and the line counter of the coverage
    /// tool can allocate some bytes one time, so a test of one count is not exact under the coverage tool.
    /// </summary>
    private static long AllocatedBytesOfCounts(Action count)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < _counts; index++)
        {
            count();
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static List<string> TypesOf(TrafficSnapshot snapshot) => [.. snapshot.Tries.Select(static count => count.Key.MessageType)];
}
