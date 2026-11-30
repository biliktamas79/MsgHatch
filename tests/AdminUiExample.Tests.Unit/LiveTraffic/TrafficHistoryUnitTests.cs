using AdminUiExample.LiveTraffic;
using ExampleApp.Traffic;

namespace AdminUiExample.Tests.Unit.LiveTraffic;

/// <summary>The windows and the rows of the live traffic page (D341).</summary>
public sealed class TrafficHistoryUnitTests
{
    private static readonly DateTime _start = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Add_SixtyOneWindows_KeepsTheLastSixtyAndDropsTheOldest()
    {
        // Arrange
        var history = new TrafficHistory();
        TrafficStats[] windows = [.. Enumerable.Range(0, 61).Select(static second => AWindow(second))];

        // Act
        Array.ForEach(windows, history.Add);

        // Assert
        Assert.Equal((60, windows[1], windows[60]), (history.Windows.Count, history.Windows[0], history.Latest));
    }

    [Fact]
    public void OutgoingRows_SwitchOff_HidesTheTestRowsAndGivesTheTriesPerSecondOfEachOutcome()
    {
        // Arrange
        var history = new TrafficHistory();
        history.Add(AWindow(0, interval: 2, outgoing:
        [
            new OutgoingTraffic("A", "Email", "Succeeded", false, 4),
            new OutgoingTraffic("A", "Email", "TransientError", false, 1),
            new OutgoingTraffic("B", "SignalR", "Suppressed", true, 6),
        ]));

        // Act
        var rows = history.OutgoingRows;

        // Assert
        var row = Assert.Single(rows);
        Assert.Equal(("A", "Email", false, 2.0, 0.5), (row.MessageType, row.Channel, row.Test, row.PerSecond["Succeeded"], row.PerSecond["TransientError"]));
        Assert.Equal(["Succeeded", "TransientError"], history.Outcomes);
    }

    [Fact]
    public void OutgoingRows_SwitchOn_ShowsTheTestRows()
    {
        // Arrange
        var history = new TrafficHistory { ShowTest = true };
        history.Add(AWindow(0, outgoing: [new OutgoingTraffic("B", "SignalR", "Suppressed", true, 6)]));

        // Act
        var rows = history.OutgoingRows;

        // Assert
        var row = Assert.Single(rows);
        Assert.Equal(("B", true, 6.0), (row.MessageType, row.Test, row.PerSecond["Suppressed"]));
    }

    [Fact]
    public void ReceivedRows_SwitchOff_HidesTheTestRowsAndGivesTheProcessedEventsPerSecond()
    {
        // Arrange
        var history = new TrafficHistory();
        history.Add(AWindow(0, interval: 5, received: [new ReceivedTraffic("A", false, 10, 1), new ReceivedTraffic("A", true, 5, 0)]));

        // Act
        var rows = history.ReceivedRows;

        // Assert
        Assert.Equal([new ReceivedRow("A", false, 2, 1)], rows);
    }

    [Fact]
    public void TriesPerSecond_SwitchOff_CountsOnlyTheTriesOfMessagesThatAreNotTest()
    {
        // Arrange
        var history = new TrafficHistory();
        history.Add(AWindow(0, interval: 2, outgoing: [new OutgoingTraffic("A", "Email", "Succeeded", false, 4), new OutgoingTraffic("A", "Email", "Suppressed", true, 8)]));
        history.Add(AWindow(2, interval: 2));

        // Act
        var rates = history.TriesPerSecond;

        // Assert
        Assert.Equal([2.0, 0.0], rates);
    }

    [Fact]
    public void SparklinePoints_TwoWindows_ScalesTheLargestRateToTheTop()
    {
        // Arrange
        var history = new TrafficHistory();
        history.Add(AWindow(0, outgoing: [new OutgoingTraffic("A", "Email", "Succeeded", false, 4)]));
        history.Add(AWindow(1, outgoing: [new OutgoingTraffic("A", "Email", "Succeeded", false, 2)]));

        // Act
        var points = history.SparklinePoints(width: 590, height: 50);

        // Assert
        Assert.Equal("0,0 10,25", points);
    }

    [Fact]
    public void Clear_AfterWindows_RemovesEachWindow()
    {
        // Arrange
        var history = new TrafficHistory();
        history.Add(AWindow(0));

        // Act
        history.Clear();

        // Assert
        Assert.Equal((0, (TrafficStats?)null, string.Empty), (history.Windows.Count, history.Latest, history.SparklinePoints(590, 50)));
    }

    private static TrafficStats AWindow(
        int second, int interval = 1, IReadOnlyList<ReceivedTraffic>? received = null, IReadOnlyList<OutgoingTraffic>? outgoing = null) =>
        new("north", Company: null, _start.AddSeconds(second), _start.AddSeconds(second + interval), interval, received ?? [], outgoing ?? []);
}
