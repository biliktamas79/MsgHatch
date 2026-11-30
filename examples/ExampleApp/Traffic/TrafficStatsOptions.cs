using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace ExampleApp.Traffic;

/// <summary>The settings of the traffic stats, from the section <c>TrafficStats</c> (D338).</summary>
public sealed class TrafficStatsOptions
{
    /// <summary>The configuration section of the options.</summary>
    public const string SectionName = "TrafficStats";

    /// <summary>The interval of a tenant in seconds until the interval API changes it, 1 to 10.</summary>
    [Range(TrafficNames.MinIntervalSeconds, TrafficNames.MaxIntervalSeconds)]
    public int DefaultIntervalSeconds { get; set; } = 5;
}

/// <summary>The source-generated validator of <see cref="TrafficStatsOptions"/>.</summary>
[OptionsValidator]
public sealed partial class TrafficStatsOptionsValidator : IValidateOptions<TrafficStatsOptions>;
