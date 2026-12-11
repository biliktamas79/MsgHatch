using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.AdminUI.Blazor.Tests.Unit;

/// <summary>
/// The closed seconds of the live traffic page and the bars, the axes, and the rows that the page draws from them (D341, D348).
/// The start of the tests, 2030-01-01 00:00:00 UTC, is a whole minute, so it is a multiple of each interval.
/// </summary>
public sealed class TrafficHistoryUnitTests
{
    private static readonly DateTime _start = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Add_MoreSecondsThanTheCapacity_KeepsTheLast600SecondsAndDropsTheOldest()
    {
        // Arrange
        var history = new TrafficHistory();

        // Act
        Array.ForEach([.. Enumerable.Range(0, 601).Select(static second => ASecond(second))], history.Add);

        // Assert
        Assert.Equal((600, _start.AddSeconds(1)), (history.Seconds.Count, history.Seconds[0].SecondUtc));
    }

    [Fact]
    public void Clear_KeptSeconds_RemovesThem()
    {
        // Arrange
        var history = new TrafficHistory();
        history.Add(ASecond(0));
        history.Add(ASecond(1));

        // Act
        history.Clear();

        // Assert
        Assert.Empty(history.Seconds);
    }

    [Fact]
    public void Bars_IntervalFive_GroupsTheSecondsIntoBarsAlignedToTheClock()
    {
        // Arrange
        var history = TenSeconds(normal: 1);

        // Act
        var bars = history.Bars(width: 600, height: 60);

        // Assert
        Assert.Equal([(580.0, 10.0, 0.0, 60.0, 0.0, 0.0), (590.0, 10.0, 0.0, 60.0, 0.0, 0.0)], Geometry(bars));
    }

    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 5)]
    [InlineData(10, 1)]
    public void Bars_OtherInterval_GroupsTheKeptSecondsAgain(int interval, int expectedBars)
    {
        // Arrange
        var history = TenSeconds(normal: 1);

        // Act
        history.Interval = interval;

        // Assert
        Assert.Equal(expectedBars, history.Bars(width: 600, height: 60).Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Interval_BelowOne_KeepsOneAndGroupsTheSecondsIntoBarsOfOneSecond_I12(int interval)
    {
        // Arrange
        var history = TenSeconds(normal: 1);

        // Act
        history.Interval = interval; // not valid: below MinIntervalSeconds

        // Assert
        Assert.Equal((1, 10), (history.Interval, history.Bars(width: 600, height: 60).Count));
    }

    [Fact]
    public void Bars_LatestBarWithTwoSeconds_HasTheWidthAndTheRateOfItsTwoSeconds()
    {
        // Arrange
        var history = new TrafficHistory();
        Array.ForEach([.. Enumerable.Range(0, 7).Select(static second => ASecond(second, Tries(normal: second < 5 ? 1 : 3)))], history.Add);

        // Act
        var bars = history.Bars(width: 600, height: 60);

        // Assert
        Assert.Equal([(580.0, 10.0, 40.0, 20.0, 40.0, 0.0), (590.0, 4.0, 0.0, 60.0, 0.0, 0.0)], Geometry(bars));
    }

    [Fact]
    public void Bars_SwitchOn_StacksTheTestPartOnTheOtherPart()
    {
        // Arrange
        var history = TenSeconds(normal: 1, test: 2);
        history.ShowTest = true;

        // Act
        var bars = history.Bars(width: 600, height: 60);

        // Assert
        Assert.Equal((40.0, 20.0, 0.0, 40.0), (bars[0].NormalY, bars[0].NormalHeight, bars[0].TestY, bars[0].TestHeight));
    }

    [Fact]
    public void Bars_SwitchOn_GivesATooltipWithTheTimeTheTriesAndTheRatesOfBothParts()
    {
        // Arrange
        var history = TenSeconds(normal: 1, test: 2);
        history.ShowTest = true;

        // Act
        var bars = history.Bars(width: 600, height: 60);

        // Assert
        Assert.Equal(["00:00:00 to 00:00:05 UTC (5 s)", "Tries: 15 (5 normal, 10 test)", "Per second: 3 (1 normal, 2 test)"], bars[0].Tooltip);
    }

    [Fact]
    public void Bars_SwitchOff_GivesATooltipWithOnlyTheNormalTries()
    {
        // Arrange
        var history = TenSeconds(normal: 1, test: 2);

        // Act
        var bars = history.Bars(width: 600, height: 60);

        // Assert
        Assert.Equal(["00:00:00 to 00:00:05 UTC (5 s)", "Tries: 5", "Per second: 1"], bars[0].Tooltip);
    }

    [Fact]
    public void Latest_LatestBarNotFull_GivesTheLatestFullBarAndItsRows()
    {
        // Arrange
        var history = new TrafficHistory();
        Array.ForEach([.. Enumerable.Range(0, 7).Select(static second => ASecond(second, Tries(normal: 2), [new ReceivedTraffic
        {
            MessageType = "A",
            Test = false,
            Processed = 1,
            FailedTries = 0,
        }]))], history.Add);

        // Act
        var latest = history.Latest;

        // Assert
        Assert.Equal((_start, 5), (latest!.FromUtc, latest.Covered));
        Assert.Equal([new TrafficReceivedRow("A", false, 1, 0)], history.ReceivedRows);
        Assert.Equal(2, Assert.Single(history.OutgoingRows).PerSecond["Succeeded"]);
    }

    [Fact]
    public void OutgoingRows_SwitchOff_HidesTheTestRows()
    {
        // Arrange
        var history = TenSeconds(normal: 1, test: 2);

        // Act
        var rows = history.OutgoingRows;

        // Assert
        Assert.Equal((false, "Succeeded"), (Assert.Single(rows).Test, Assert.Single(history.Outcomes)));
    }

    [Theory]
    [InlineData(0, "0,0.5,1")]
    [InlineData(2, "0,1,2")]
    [InlineData(6, "0,2,4,6")]
    [InlineData(7, "0,5,10")]
    [InlineData(12, "0,5,10,15")]
    [InlineData(40, "0,20,40")]
    public void AxisTicks_HighestRate_GivesARoundScaleFromZero(int perSecond, string labels)
    {
        // Arrange
        var history = TenSeconds(normal: perSecond);

        // Act
        var ticks = history.AxisTicks(height: 60);

        // Assert
        Assert.Equal((labels, 60.0, 0.0), (string.Join(',', ticks.Select(static tick => tick.Label)), ticks[0].Position, ticks[^1].Position));
    }

    [Fact]
    public void TimeTicks_IntervalFive_GivesATickEachThirtySecondsWithTheWholeMinutesInShortForm()
    {
        // Arrange
        var history = TenSeconds(normal: 1);

        // Act
        var ticks = history.TimeTicks(width: 600);

        // Assert
        Assert.Equal(
            "23:55:30,23:56,23:56:30,23:57,23:57:30,23:58,23:58:30,23:59,23:59:30,00:00",
            string.Join(',', ticks.Select(static tick => tick.Label)));
        Assert.Equal((40.0, 580.0), (ticks[0].Position, ticks[^1].Position));
    }

    [Fact]
    public void TimeTicks_IntervalTen_GivesATickOnEachWholeMinute()
    {
        // Arrange
        var history = TenSeconds(normal: 1);
        history.Interval = 10;

        // Act
        var ticks = history.TimeTicks(width: 600);

        // Assert
        Assert.Equal("23:51,23:52,23:53,23:54,23:55,23:56,23:57,23:58,23:59,00:00", string.Join(',', ticks.Select(static tick => tick.Label)));
    }

    [Fact]
    public void Bars_NoSecond_GivesNoBarAndNoTimeTick()
    {
        // Arrange
        var history = new TrafficHistory();

        // Act
        var parts = (history.Bars(600, 60).Count, history.TimeTicks(600).Count, history.Latest);

        // Assert
        Assert.Equal((0, 0, (TrafficBarData?)null), parts);
    }

    /// <summary>The seconds 0 to 9, each with the given tries of messages that are not test and of test messages.</summary>
    private static TrafficHistory TenSeconds(int normal, int test = 0)
    {
        var history = new TrafficHistory();
        Array.ForEach([.. Enumerable.Range(0, 10).Select(second => ASecond(second, Tries(normal, test)))], history.Add);
        return history;
    }

    private static IReadOnlyList<OutgoingTraffic> Tries(int normal, int test = 0) =>
    [
        new OutgoingTraffic { MessageType = "A", Channel = "Email", Outcome = PublishOutcome.Succeeded, Test = false, Tries = normal },
        .. test > 0 ? [new OutgoingTraffic { MessageType = "A", Channel = "Email", Outcome = PublishOutcome.Suppressed, Test = true, Tries = test }] : Array.Empty<OutgoingTraffic>(),
    ];

    private static TrafficSecond ASecond(int second, IReadOnlyList<OutgoingTraffic>? outgoing = null, IReadOnlyList<ReceivedTraffic>? received = null) =>
        new() { Tenant = "north", Company = null, SecondUtc = _start.AddSeconds(second), Received = received ?? [], Outgoing = outgoing ?? [] };

    private static List<(double X, double Width, double NormalY, double NormalHeight, double TestY, double TestHeight)> Geometry(IReadOnlyList<TrafficBar> bars) =>
        [.. bars.Select(static bar => (bar.X, bar.Width, bar.NormalY, bar.NormalHeight, bar.TestY, bar.TestHeight))];
}
