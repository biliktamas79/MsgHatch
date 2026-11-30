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

    /// <summary>The tries per second of each window that the switch shows, oldest first.</summary>
    public IReadOnlyList<double> TriesPerSecond => [.. _windows.Select(window => PerSecond(window.Outgoing.Where(Shows).Sum(static row => row.Tries), window))];

    /// <summary>The points of an SVG polyline of <see cref="TriesPerSecond"/>, scaled to the largest rate.</summary>
    /// <param name="width">The width of the drawing.</param>
    /// <param name="height">The height of the drawing.</param>
    /// <returns>The points, for example <c>0,40 10,20</c>, or empty with no window.</returns>
    public string SparklinePoints(double width, double height)
    {
        var rates = TriesPerSecond;
        if (rates.Count == 0)
        {
            return string.Empty;
        }

        var top = Math.Max(rates.Max(), 1);
        var step = width / (Capacity - 1);
        return string.Join(' ', rates.Select((rate, index) => string.Create(CultureInfo.InvariantCulture, $"{index * step:0.#},{height - (rate / top * height):0.#}")));
    }

    private bool Shows(ReceivedTraffic row) => ShowTest || !row.Test;

    private bool Shows(OutgoingTraffic row) => ShowTest || !row.Test;

    private static double PerSecond(long count, TrafficStats window) => (double)count / window.IntervalSeconds;
}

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
