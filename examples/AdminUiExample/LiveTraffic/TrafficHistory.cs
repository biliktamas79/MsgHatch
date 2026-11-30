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
    /// The stacked bars of the tries per second of each window, newest on the right: the tries of the messages that are
    /// not test at the bottom, and the tries of the test messages on top while <see cref="ShowTest"/> is on. The largest
    /// bar has the full height.
    /// </summary>
    /// <param name="width">The width of the drawing, with room for <see cref="Capacity"/> bars.</param>
    /// <param name="height">The height of the drawing.</param>
    /// <returns>One bar for each window, oldest first.</returns>
    public IReadOnlyList<TrafficBar> Bars(double width, double height)
    {
        var rates = _windows.Select(window => (Window: window, Normal: TriesPerSecond(window, test: false), Test: ShowTest ? TriesPerSecond(window, test: true) : 0)).ToArray();
        var top = Math.Max(rates.Select(static rate => rate.Normal + rate.Test).DefaultIfEmpty().Max(), 1);
        var slot = width / Capacity;
        return
        [
            .. rates.Select((rate, index) =>
            {
                var normalHeight = rate.Normal / top * height;
                var testHeight = rate.Test / top * height;
                return new TrafficBar(
                    (Capacity - rates.Length + index) * slot, slot, height - normalHeight, normalHeight, height - normalHeight - testHeight, testHeight,
                    TitleOf(rate.Window, rate.Normal, rate.Test));
            }),
        ];
    }

    private string TitleOf(TrafficStats window, double normal, double test) =>
        string.Create(CultureInfo.InvariantCulture, $"{window.WindowStartUtc:HH:mm:ss} to {window.WindowEndUtc:HH:mm:ss} UTC: {normal:0.##} tries per second")
        + (ShowTest ? string.Create(CultureInfo.InvariantCulture, $", {test:0.##} test tries per second") : string.Empty);

    private static double TriesPerSecond(TrafficStats window, bool test) =>
        PerSecond(window.Outgoing.Where(row => row.Test == test).Sum(static row => row.Tries), window);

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
/// <param name="Title">The tooltip of the bar, with the window and the rates.</param>
public sealed record TrafficBar(double X, double Width, double NormalY, double NormalHeight, double TestY, double TestHeight, string Title);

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
