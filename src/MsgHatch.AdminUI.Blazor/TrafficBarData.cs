using MsgHatch.Domain.Traffic;

namespace MsgHatch.AdminUI.Blazor;

/// <summary>The seconds of one bar.</summary>
/// <param name="StartSecond">The start of the bar, in seconds since the Unix epoch, a multiple of the interval.</param>
/// <param name="Covered">The seconds of the bar that the page has, which is the interval for a full bar.</param>
/// <param name="Seconds">The seconds of the bar.</param>
/// <param name="Normal">The tries of the messages that are not test.</param>
/// <param name="Test">The tries of the test messages.</param>
[Equatable]
internal sealed partial record TrafficBarData(long StartSecond, int Covered, [property: SequenceEquality] IReadOnlyList<TrafficSecond> Seconds, long Normal, long Test)
{
    /// <summary>The start of the bar.</summary>
    public DateTime FromUtc => DateTime.UnixEpoch.AddSeconds(StartSecond);

    /// <summary>The end of the seconds of the bar that the page has.</summary>
    public DateTime ToUtc => FromUtc.AddSeconds(Covered);
}
