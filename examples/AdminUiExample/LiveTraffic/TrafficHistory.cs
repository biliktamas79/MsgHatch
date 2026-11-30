using System.Globalization;
using ExampleApp.Traffic;

namespace AdminUiExample.LiveTraffic;

/// <summary>
/// The last 60 windows of the scope of the live traffic page (D341), and the rows of the page: the rates per second of
/// the latest window and the sparkline of the tries. The switch <see cref="ShowTest"/> hides the test rows with no call
/// to the server.
/// </summary>
public sealed class TrafficHistory
{
    /// <summary>The number of windows that the history keeps.</summary>
    public const int Capacity = 60;

    private readonly Queue<TrafficStats> _windows = new();

    /// <summary>True to show the rows of the test messages.</summary>
    public bool ShowTest { get; set; }

    /// <summary>The windows, oldest first.</summary>
    public IReadOnlyList<TrafficStats> Windows => [.. _windows];

    /// <summary>The latest window, or null before the first one.</summary>
    public TrafficStats? Latest { get; private set; }

    /// <summary>Adds a window, and drops the oldest one above <see cref="Capacity"/>.</summary>
    /// <param name="window">The window.</param>
    public void Add(TrafficStats window)
    {
        ArgumentNullException.ThrowIfNull(window);
        _windows.Enqueue(window);
        while (_windows.Count > Capacity)
        {
            _windows.Dequeue();
        }

        Latest = window;
    }

    /// <summary>Removes each window, for example after a change of the scope.</summary>
    public void Clear()
    {
        _windows.Clear();
        Latest = null;
    }

    /// <summary>The received rows of the latest window that the switch shows.</summary>
    public IReadOnlyList<ReceivedRow> ReceivedRows => Latest is null
        ? []
        : [.. Latest.Received.Where(Shows).Select(row => new ReceivedRow(row.MessageType, row.Test, PerSecond(row.Processed, Latest), row.FailedTries))];

    /// <summary>The outcomes of the outgoing rows of the latest window that the switch shows, one column each.</summary>
    public IReadOnlyList<string> Outcomes => Latest is null
        ? []
        : [.. Latest.Outgoing.Where(Shows).Select(static row => row.Outcome).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>The outgoing rows of the latest window that the switch shows, with the tries per second of each outcome.</summary>
    public IReadOnlyList<OutgoingRow> OutgoingRows => Latest is null
        ? []
        : [
            .. Latest.Outgoing.Where(Shows)
                .GroupBy(static row => (row.MessageType, row.Channel, row.Test))
                .Select(group => new OutgoingRow(
                    group.Key.MessageType, group.Key.Channel, group.Key.Test,
                    group.ToDictionary(static row => row.Outcome, row => PerSecond(row.Tries, Latest), StringComparer.Ordinal))),
        ];

    /// <summary>
    /// The stacked bars of the windows on a time axis that ends with the latest window. A bar starts at the start of its
    /// window, and its width is the interval of the window. Its height is the tries per second, so its area is the tries
    /// of the window: the tries of the messages that are not test at the bottom, and the tries of the test messages on top
    /// while <see cref="ShowTest"/> is on. The highest bar has the full height. The axis spans the kept windows, but at
    /// least <see cref="Capacity"/> times the latest interval, and a window before the start of the axis drops out.
    /// </summary>
    /// <param name="width">The width of the drawing.</param>
    /// <param name="height">The height of the drawing.</param>
    /// <returns>One bar for each window, oldest first.</returns>
    public IReadOnlyList<TrafficBar> Bars(double width, double height)
    {
        if (Latest is null)
        {
            return [];
        }

        var spanSeconds = Math.Max(_windows.Sum(static window => window.IntervalSeconds), Capacity * Latest.IntervalSeconds);
        var spanStartUtc = Latest.WindowEndUtc.AddSeconds(-spanSeconds);
        var counts = _windows
            .Where(window => window.WindowEndUtc > spanStartUtc)
            .Select(window => (Window: window, Normal: TriesOf(window, test: false), Test: ShowTest ? TriesOf(window, test: true) : 0))
            .ToArray();
        var top = Math.Max(counts.Select(static count => PerSecond(count.Normal + count.Test, count.Window)).DefaultIfEmpty().Max(), 1);
        return
        [
            .. counts.Select(count =>
            {
                var left = Math.Max((count.Window.WindowStartUtc - spanStartUtc).TotalSeconds, 0);
                var right = (count.Window.WindowEndUtc - spanStartUtc).TotalSeconds;
                var normalHeight = PerSecond(count.Normal, count.Window) / top * height;
                var testHeight = PerSecond(count.Test, count.Window) / top * height;
                return new TrafficBar(
                    left * width / spanSeconds, (right - left) * width / spanSeconds, height - normalHeight, normalHeight,
                    height - normalHeight - testHeight, testHeight, count.Window.WindowStartUtc, TooltipOf(count.Window, count.Normal, count.Test));
            }),
        ];
    }

    /// <summary>
    /// The lines of the tooltip of a bar: the window, the tries of the window, and the tries per second. While
    /// <see cref="ShowTest"/> is on, the lines split the tries into the normal and the test tries.
    /// </summary>
    private IReadOnlyList<string> TooltipOf(TrafficStats window, long normal, long test) =>
    [
        Invariant($"{window.WindowStartUtc:HH:mm:ss} to {window.WindowEndUtc:HH:mm:ss} UTC ({window.IntervalSeconds} s)"),
        ShowTest ? Invariant($"Tries: {normal + test} ({normal} normal, {test} test)") : Invariant($"Tries: {normal}"),
        ShowTest
            ? Invariant($"Per second: {PerSecond(normal + test, window):0.##} ({PerSecond(normal, window):0.##} normal, {PerSecond(test, window):0.##} test)")
            : Invariant($"Per second: {PerSecond(normal, window):0.##}"),
    ];

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    private static long TriesOf(TrafficStats window, bool test) => window.Outgoing.Where(row => row.Test == test).Sum(static row => row.Tries);

    private bool Shows(ReceivedTraffic row) => ShowTest || !row.Test;

    private bool Shows(OutgoingTraffic row) => ShowTest || !row.Test;

    private static double PerSecond(long count, TrafficStats window) => (double)count / window.IntervalSeconds;
}

/// <summary>One stacked bar of the chart of the page, in the units of the drawing.</summary>
/// <param name="X">The left edge of the bar.</param>
/// <param name="Width">The width of the bar.</param>
/// <param name="NormalY">The top edge of the part of the messages that are not test.</param>
/// <param name="NormalHeight">The height of the part of the messages that are not test.</param>
/// <param name="TestY">The top edge of the part of the test messages, which sits on the other part.</param>
/// <param name="TestHeight">The height of the part of the test messages, or 0 while the switch is off.</param>
/// <param name="WindowStartUtc">The start of the window of the bar, which identifies the bar.</param>
/// <param name="Tooltip">The lines of the tooltip: the window, the tries, and the tries per second.</param>
public sealed record TrafficBar(
    double X, double Width, double NormalY, double NormalHeight, double TestY, double TestHeight, DateTime WindowStartUtc, IReadOnlyList<string> Tooltip);

/// <summary>One received row of the page.</summary>
/// <param name="MessageType">The message type.</param>
/// <param name="Test">True for the test events.</param>
/// <param name="ProcessedPerSecond">The processed events per second.</param>
/// <param name="FailedTries">The failed tries in the window.</param>
public sealed record ReceivedRow(string MessageType, bool Test, double ProcessedPerSecond, long FailedTries);

/// <summary>One outgoing row of the page.</summary>
/// <param name="MessageType">The message type.</param>
/// <param name="Channel">The channel.</param>
/// <param name="Test">True for the tries of test messages.</param>
/// <param name="PerSecond">The tries per second of each outcome.</param>
public sealed record OutgoingRow(string MessageType, string Channel, bool Test, IReadOnlyDictionary<string, double> PerSecond);
