using ExampleApp.Traffic;
using Microsoft.Extensions.Time.Testing;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Tests.Unit.TestTypes;
using static ExampleApp.Tests.Unit.TestTypes.TrafficMessages;

namespace ExampleApp.Tests.Unit.Traffic;

/// <summary>The counts of each second of the traffic counter (D337): the second of each count, the reset, and no allocation.</summary>
public sealed class TrafficCounterUnitTests
{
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
    public void AddTry_KeyWithACounterInItsSecond_AllocatesNothing()
    {
        // Arrange
        var counter = new TrafficCounter(_time);
        var message = AnOutgoingMessage();
        counter.AddTry(message, PublishOutcome.Succeeded);
        var before = GC.GetAllocatedBytesForCurrentThread();

        // Act
        counter.AddTry(message, PublishOutcome.Succeeded);

        // Assert
        Assert.Equal((0L, 2L), (GC.GetAllocatedBytesForCurrentThread() - before, Assert.Single(counter.Take(_second).Tries).Tries));
    }

    [Fact]
    public void AddProcessed_KeyWithACounterInItsSecond_AllocatesNothing()
    {
        // Arrange
        var counter = new TrafficCounter(_time);
        var message = AReceivedMessage();
        counter.AddProcessed(message);
        var before = GC.GetAllocatedBytesForCurrentThread();

        // Act
        counter.AddProcessed(message);

        // Assert
        Assert.Equal((0L, 2L), (GC.GetAllocatedBytesForCurrentThread() - before, Assert.Single(counter.Take(_second).Received).Processed));
    }

    private static List<string> TypesOf(TrafficSnapshot snapshot) => [.. snapshot.Tries.Select(static count => count.Key.MessageType)];
}
