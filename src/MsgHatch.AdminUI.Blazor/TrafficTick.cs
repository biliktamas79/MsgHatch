namespace MsgHatch.AdminUI.Blazor;

/// <summary>One tick of an axis of the chart of the page.</summary>
/// <param name="Position">The position of the tick: from the top for the y-axis, and from the left for the time axis.</param>
/// <param name="Label">The label of the tick, for example <c>2.5</c> or <c>19:41</c>.</param>
internal sealed record TrafficTick(double Position, string Label);
