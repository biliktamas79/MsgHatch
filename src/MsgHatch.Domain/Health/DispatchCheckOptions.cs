using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MsgHatch.Domain.Health;

/// <summary>The options of the dispatch check of <c>WithDispatchHealthCheck</c> (D435, D436).</summary>
public sealed class DispatchCheckOptions : IValidatableObject
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:DispatchCheck</c>, by default
    /// <c>MsgHatch:DispatchCheck</c>.
    /// </summary>
    public const string SectionKey = "DispatchCheck";

    /// <summary>The name of the registration.</summary>
    [Required]
    public string Name { get; set; } = "msghatch-dispatch";

    /// <summary>The tags of the host. The registration also has the tags <c>msghatch</c> and <c>msghatch-dispatch</c>.</summary>
    public IList<string> Tags { get; } = [];

    /// <summary>The time limit of a run, from 1 millisecond to 5 minutes, or null for no limit.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:00.001", "00:05:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan? Timeout { get; set; }

    /// <summary>The status when a dispatch loop does not run: <see cref="HealthStatus.Unhealthy"/> or <see cref="HealthStatus.Degraded"/>.</summary>
    [AllowedValues(HealthStatus.Unhealthy, HealthStatus.Degraded)]
    public HealthStatus FailureStatus { get; set; } = HealthStatus.Unhealthy;

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => HealthCheckTags.Validate(Tags);
}
