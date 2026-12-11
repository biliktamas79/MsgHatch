namespace MsgHatch.AdminUI.Blazor;

/// <summary>One stacked bar of the chart of the page, in the units of the drawing.</summary>
/// <param name="X">The left edge of the bar.</param>
/// <param name="Width">The width of the bar.</param>
/// <param name="NormalY">The top edge of the part of the messages that are not test.</param>
/// <param name="NormalHeight">The height of the part of the messages that are not test.</param>
/// <param name="TestY">The top edge of the part of the test messages, which sits on the other part.</param>
/// <param name="TestHeight">The height of the part of the test messages, or 0 while the switch is off.</param>
/// <param name="StartSecond">The start of the bar, which identifies the bar.</param>
/// <param name="Tooltip">The lines of the tooltip: the time, the tries, and the tries per second.</param>
[Equatable]
internal sealed partial record TrafficBar(
    double X, double Width, double NormalY, double NormalHeight, double TestY, double TestHeight, long StartSecond, [property: SequenceEquality] IReadOnlyList<string> Tooltip);
