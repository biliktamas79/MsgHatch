using System.Globalization;
using MsgHatch.Domain.Traffic;

namespace MsgHatch.AdminUI.Blazor;

/// <summary>
/// The closed seconds of the scope of the live traffic page (D348), and the parts of the page that it draws from them. The
/// page groups the seconds into bars of its own <see cref="Interval"/>, aligned to the clock, so a change of the interval
/// groups the kept seconds again at once, with no gap and no lost count. The switch <see cref="ShowTest"/> hides the test
/// traffic with no call to the server. The history groups its seconds one time for each change of its seconds or its
/// interval, and each member reads these groups.
/// </summary>
internal sealed class TrafficHistory
{
    /// <summary>The number of bars of the chart.</summary>
    public const int BarCount = 60;

    /// <summary>The shortest interval of a bar, in seconds.</summary>
    public const int MinIntervalSeconds = 1;

    /// <summary>The longest interval of a bar, in seconds.</summary>
    public const int MaxIntervalSeconds = 10;

    /// <summary>The seconds that the history keeps: the seconds of <see cref="BarCount"/> bars of the longest interval.</summary>
    public const int Capacity = BarCount * MaxIntervalSeconds;

    private static readonly int[] _timeTickSteps = [5, 10, 15, 30, 60, 120, 300, 600];
    private readonly Queue<TrafficSecond> _seconds = new();
    private List<TrafficBarData>? _groups;

    /// <summary>True to show the rows and the bar parts of the test messages.</summary>
    public bool ShowTest { get; set; }

    /// <summary>
    /// The length of a bar in seconds, <see cref="MinIntervalSeconds"/> to <see cref="MaxIntervalSeconds"/>. A value below
    /// <see cref="MinIntervalSeconds"/> is kept as <see cref="MinIntervalSeconds"/> (I-12).
    /// </summary>
    public int Interval
    {
        get;
        set
        {
            field = Math.Max(value, MinIntervalSeconds);
            _groups = null;
        }
    } = 5;

    /// <summary>The kept seconds, oldest first.</summary>
    public IReadOnlyList<TrafficSecond> Seconds => [.. _seconds];

    /// <summary>The latest full bar, or the latest bar while no bar is full, or null before the first second.</summary>
    public TrafficBarData? Latest
    {
        get
        {
            var groups = Groups();
            return groups.LastOrDefault(group => group.Covered == Interval) ?? groups.LastOrDefault();
        }
    }

    /// <summary>Removes the kept seconds, for example before the watch of another scope.</summary>
    public void Clear()
    {
        _seconds.Clear();
        _groups = null;
    }

    /// <summary>Adds a closed second, and drops the oldest one above <see cref="Capacity"/>.</summary>
    /// <param name="second">The closed second.</param>
    public void Add(TrafficSecond second)
    {
        ArgumentNullException.ThrowIfNull(second);
        _seconds.Enqueue(second);
        while (_seconds.Count > Capacity)
        {
            _seconds.Dequeue();
        }

        _groups = null;
    }

    /// <summary>The received rows of <see cref="Latest"/> that the switch shows.</summary>
    public IReadOnlyList<TrafficReceivedRow> ReceivedRows => Latest is { } latest
        ? [
            .. latest.Seconds.SelectMany(static second => second.Received).Where(Shows)
                .GroupBy(static row => (row.MessageType, row.Test))
                .Select(group => new TrafficReceivedRow(group.Key.MessageType, group.Key.Test, PerSecond(group.Sum(static row => row.Processed), latest), group.Sum(static row => row.FailedTries)))
                .OrderBy(static row => row.MessageType, StringComparer.Ordinal).ThenBy(static row => row.Test),
        ]
        : [];

    /// <summary>
    /// The outcomes of the outgoing rows of <see cref="Latest"/> that the switch shows, one column each. An outcome that the
    /// enum does not define is "Unknown" (D549).
    /// </summary>
    public IReadOnlyList<string> Outcomes => Latest is { } latest
        ? [.. latest.Seconds.SelectMany(static second => second.Outgoing).Where(Shows).Select(static row => EnumTexts.TextOf(row.Outcome)).Distinct().Order(StringComparer.Ordinal)]
        : [];

    /// <summary>The outgoing rows of <see cref="Latest"/> that the switch shows, with the tries per second of each outcome.</summary>
    public IReadOnlyList<TrafficOutgoingRow> OutgoingRows => Latest is { } latest
        ? [
            .. latest.Seconds.SelectMany(static second => second.Outgoing).Where(Shows)
                .GroupBy(static row => (row.MessageType, row.Channel, row.Test))
                .Select(group => new TrafficOutgoingRow(
                    group.Key.MessageType, group.Key.Channel, group.Key.Test,
                    group.GroupBy(static row => EnumTexts.TextOf(row.Outcome))
                        .ToDictionary(static outcome => outcome.Key, outcome => PerSecond(outcome.Sum(static row => row.Tries), latest), StringComparer.Ordinal)))
                .OrderBy(static row => row.MessageType, StringComparer.Ordinal).ThenBy(static row => row.Channel, StringComparer.Ordinal).ThenBy(static row => row.Test),
        ]
        : [];

    /// <summary>
    /// The stacked bars of the last <see cref="BarCount"/> bars on a time axis that ends with the latest bar. A bar starts
    /// at the start of its interval, and its width is the interval, or the seconds so far of the latest bar. Its height is
    /// the tries per second, so its area is the tries of the bar: the tries of the messages that are not test at the
    /// bottom, and the tries of the test messages on top while <see cref="ShowTest"/> is on. The top of the scale of
    /// <see cref="AxisTicks"/> has the full height.
    /// </summary>
    /// <param name="width">The width of the drawing.</param>
    /// <param name="height">The height of the drawing.</param>
    /// <returns>One bar for each interval with seconds, oldest first.</returns>
    public IReadOnlyList<TrafficBar> Bars(double width, double height)
    {
        var groups = Groups();
        if (groups.Count == 0)
        {
            return [];
        }

        var (spanStart, spanSeconds) = SpanOf(groups);
        var top = ScaleOf(groups.Max(group => PerSecond(group.Normal + TestOf(group), group))).Top;
        return
        [
            .. groups.Select(group =>
            {
                var normalHeight = PerSecond(group.Normal, group) * height / top;
                var testHeight = PerSecond(TestOf(group), group) * height / top;
                var seconds = group == groups[^1] ? group.Covered : Interval;
                return new TrafficBar(
                    (group.StartSecond - spanStart) * width / spanSeconds, seconds * width / spanSeconds, height - normalHeight, normalHeight,
                    height - normalHeight - testHeight, testHeight, group.StartSecond, TooltipOf(group));
            }),
        ];
    }

    /// <summary>
    /// The ticks of the y-axis of the bars, in tries per second, from 0 at the bottom to the top of the scale. The top is
    /// the highest bar, at least 1, rounded up to a step of 1, 2, or 5 times a power of 10, so the axis has at most 4
    /// steps above 0.
    /// </summary>
    /// <param name="height">The height of the drawing.</param>
    /// <returns>The ticks, from the bottom to the top.</returns>
    public IReadOnlyList<TrafficTick> AxisTicks(double height)
    {
        var groups = Groups();
        var (top, step) = ScaleOf(groups.Count == 0 ? 0 : groups.Max(group => PerSecond(group.Normal + TestOf(group), group)));
        var steps = (int)Math.Round(top / step);
        return [.. Enumerable.Range(0, steps + 1).Select(index => index * step).Select(value => new TrafficTick(height - (value * height / top), Invariant($"{value:0.##}")))];
    }

    /// <summary>
    /// The ticks of the time axis: the times at a round step of 5 seconds to 10 minutes, so the axis has about 10 ticks.
    /// The steps of 1 minute and more fall on whole minutes, and the shorter steps include each whole minute. A tick on a
    /// whole minute shows <c>HH:mm</c>, and another tick <c>HH:mm:ss</c>.
    /// </summary>
    /// <param name="width">The width of the drawing.</param>
    /// <returns>The ticks, from the left to the right.</returns>
    public IReadOnlyList<TrafficTick> TimeTicks(double width)
    {
        var groups = Groups();
        if (groups.Count == 0)
        {
            return [];
        }

        var (spanStart, spanSeconds) = SpanOf(groups);
        var step = _timeTickSteps.FirstOrDefault(step => step >= spanSeconds / 10, _timeTickSteps[^1]);
        var first = (spanStart + step - 1) / step * step;
        return
        [
            .. Enumerable.Range(0, (int)((spanStart + spanSeconds - first) / step) + 1)
                .Select(index => first + (index * step))
                .Select(second => new TrafficTick(
                    (second - spanStart) * width / spanSeconds,
                    Invariant($"{DateTime.UnixEpoch.AddSeconds(second):HH:mm}") + (second % 60 == 0 ? string.Empty : Invariant($":{second % 60:00}")))),
        ];
    }

    private (long Start, long Seconds) SpanOf(IReadOnlyList<TrafficBarData> groups)
    {
        long spanSeconds = BarCount * Interval;
        return (groups[^1].StartSecond + Interval - spanSeconds, spanSeconds);
    }

    private List<TrafficBarData> Groups() => _groups ??= GroupsOf(Interval);

    private List<TrafficBarData> GroupsOf(int interval) =>
        [
            .. _seconds
                .GroupBy(second => UnixSecondOf(second) / interval * interval)
                .Select(group => new TrafficBarData(
                    group.Key, group.Count(), [.. group], TriesOf(group, test: false), TriesOf(group, test: true)))
                .TakeLast(BarCount),
        ];

    /// <summary>
    /// The lines of the tooltip of a bar: the time, the tries, and the tries per second. While <see cref="ShowTest"/> is
    /// on, the lines split the tries into the normal and the test tries.
    /// </summary>
    private IReadOnlyList<string> TooltipOf(TrafficBarData group)
    {
        var start = DateTime.UnixEpoch.AddSeconds(group.StartSecond);
        var test = TestOf(group);
        return
        [
            Invariant($"{start:HH:mm:ss} to {start.AddSeconds(group.Covered):HH:mm:ss} UTC ({group.Covered} s)"),
            ShowTest ? Invariant($"Tries: {group.Normal + test} ({group.Normal} normal, {test} test)") : Invariant($"Tries: {group.Normal}"),
            ShowTest
                ? Invariant($"Per second: {PerSecond(group.Normal + test, group):0.##} ({PerSecond(group.Normal, group):0.##} normal, {PerSecond(test, group):0.##} test)")
                : Invariant($"Per second: {PerSecond(group.Normal, group):0.##}"),
        ];
    }

    private long TestOf(TrafficBarData group) => ShowTest ? group.Test : 0;

    private static (double Top, double Step) ScaleOf(double highest)
    {
        var range = Math.Max(highest, 1);
        var roughStep = range / 3;
        var power = Math.Pow(10, Math.Floor(Math.Log10(roughStep)));
        var fraction = roughStep / power;
        var step = (fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 5 ? 5 : 10) * power;
        return (Math.Ceiling(range / step) * step, step);
    }

    private static long TriesOf(IEnumerable<TrafficSecond> seconds, bool test) =>
        seconds.SelectMany(static second => second.Outgoing).Where(row => row.Test == test).Sum(static row => row.Tries);

    private static long UnixSecondOf(TrafficSecond second) => (long)(second.SecondUtc - DateTime.UnixEpoch).TotalSeconds;

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private bool Shows(ReceivedTraffic row) => ShowTest || !row.Test;

    private bool Shows(OutgoingTraffic row) => ShowTest || !row.Test;

    private static double PerSecond(long count, TrafficBarData group) => (double)count / group.Covered;
}

