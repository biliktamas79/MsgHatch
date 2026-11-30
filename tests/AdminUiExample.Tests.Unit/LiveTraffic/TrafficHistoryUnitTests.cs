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
    public void Bars_SwitchOff_GivesTheIntervalAsWidthAndOnlyThePartThatIsNotTest()
    {
        // Arrange
        var history = TwoWindows(showTest: false);

        // Act
        var bars = history.Bars(width: 600, height: 60);

        // Assert
        Assert.Equal([(570.0, 20.0, 0.0, 60.0, 0.0, 0.0), (590.0, 10.0, 30.0, 30.0, 30.0, 0.0)], Geometry(bars));
    }

    [Fact]
    public void Bars_SwitchOn_StacksTheTestPartOnTheOtherPart()
    {
        // Arrange
        var history = TwoWindows(showTest: true);

        // Act
        var bars = history.Bars(width: 600, height: 60);

        // Assert
        Assert.Equal([(570.0, 20.0, 40.0, 20.0, 0.0, 40.0), (590.0, 10.0, 50.0, 10.0, 50.0, 0.0)], Geometry(bars));
    }

    [Fact]
    public void Bars_SwitchOn_GivesATooltipWithTheWindowTheTriesAndTheRatesOfBothParts()
    {
        // Arrange
        var history = TwoWindows(showTest: true);

        // Act
        var bars = history.Bars(width: 600, height: 60);

        // Assert
        Assert.Equal(
            [
                ["00:00:00 to 00:00:02 UTC (2 s)", "Tries: 12 (4 normal, 8 test)", "Per second: 6 (2 normal, 4 test)"],
                ["00:00:02 to 00:00:03 UTC (1 s)", "Tries: 1 (1 normal, 0 test)", "Per second: 1 (1 normal, 0 test)"],
            ],
            bars.Select(static bar => bar.Tooltip));
    }

    [Fact]
    public void Bars_SwitchOff_GivesATooltipWithOnlyTheNormalTries()
    {
        // Arrange
        var history = TwoWindows(showTest: false);

        // Act
        var bars = history.Bars(width: 600, height: 60);

        // Assert
        Assert.Equal(["00:00:00 to 00:00:02 UTC (2 s)", "Tries: 4", "Per second: 2"], bars[0].Tooltip);
    }

    [Fact]
    public void Bars_WindowsBeforeAndAcrossTheStartOfTheAxis_DropOutOrGetCut()
    {
        // Arrange
        var history = new TrafficHistory();
        history.Add(AWindow(0, interval: 1));
        history.Add(AWindow(1, interval: 10));
        history.Add(AWindow(65, interval: 1));

        // Act
        var bars = history.Bars(width: 600, height: 60);

        // Assert
        Assert.Equal([(0.0, 50.0, 60.0, 0.0, 60.0, 0.0), (590.0, 10.0, 60.0, 0.0, 60.0, 0.0)], Geometry(bars));
    }

    [Fact]
    public void Bars_NoTraffic_KeepsTheScaleOfOneTryPerSecond()
    {
        // Arrange
        var history = new TrafficHistory();
        history.Add(AWindow(0));

        // Act
        var bars = history.Bars(width: 600, height: 60);

        // Assert
        Assert.Equal([(590.0, 10.0, 60.0, 0.0, 60.0, 0.0)], Geometry(bars));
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
        Assert.Equal((0, (TrafficStats?)null, 0), (history.Windows.Count, history.Latest, history.Bars(600, 60).Count));
    }

    /// <summary>Two windows: 2 tries and 4 test tries per second in 2 seconds, then 1 try per second in 1 second.</summary>
    private static TrafficHistory TwoWindows(bool showTest)
    {
        var history = new TrafficHistory { ShowTest = showTest };
        history.Add(AWindow(0, interval: 2, outgoing: [new OutgoingTraffic("A", "Email", "Succeeded", false, 4), new OutgoingTraffic("A", "Email", "Suppressed", true, 8)]));
        history.Add(AWindow(2, interval: 1, outgoing: [new OutgoingTraffic("B", "SignalR", "Succeeded", false, 1)]));
        return history;
    }

    private static List<(double X, double Width, double NormalY, double NormalHeight, double TestY, double TestHeight)> Geometry(IReadOnlyList<TrafficBar> bars) =>
        [.. bars.Select(static bar => (bar.X, bar.Width, bar.NormalY, bar.NormalHeight, bar.TestY, bar.TestHeight))];

    private static TrafficStats AWindow(
        int second, int interval = 1, IReadOnlyList<ReceivedTraffic>? received = null, IReadOnlyList<OutgoingTraffic>? outgoing = null) =>
        new("north", Company: null, _start.AddSeconds(second), _start.AddSeconds(second + interval), interval, received ?? [], outgoing ?? []);
}
