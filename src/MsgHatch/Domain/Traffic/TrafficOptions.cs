using System.ComponentModel.DataAnnotations;

namespace MsgHatch.Domain.Traffic;

/// <summary>The settings of the traffic monitoring (D343).</summary>
public sealed class TrafficOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:Traffic</c>, by default
    /// <c>MsgHatch:Traffic</c>.
    /// </summary>
    public const string SectionKey = "Traffic";

    /// <summary>
    /// The closed seconds that the monitor keeps for each tenant, 60 to 3600. A new watch gets them first, so its chart is
    /// full at once and after a reconnect. 600 seconds fill 60 bars of the longest interval of 10 seconds.
    /// </summary>
    [Range(60, 3600)]
    public int HistorySeconds { get; set; } = 600;
}
