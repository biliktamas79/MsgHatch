using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace ExampleApp.Traffic;

/// <summary>The settings of the traffic stats, from the section <c>TrafficStats</c> (D338).</summary>
public sealed class TrafficStatsOptions
{
    /// <summary>The configuration section of the options.</summary>
    public const string SectionName = "TrafficStats";

    /// <summary>
    /// The closed seconds that the publisher keeps for each tenant, 60 to 3600. <c>Watch</c> gives them to a new watcher,
    /// so its chart is full at once and after a reconnect. 600 seconds fill 60 bars of the longest interval of 10 seconds.
    /// </summary>
    [Range(60, 3600)]
    public int HistorySeconds { get; set; } = 600;
}

/// <summary>The source-generated validator of <see cref="TrafficStatsOptions"/>.</summary>
[OptionsValidator]
public sealed partial class TrafficStatsOptionsValidator : IValidateOptions<TrafficStatsOptions>;
