using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;

namespace MsgHatch.Domain.Health;

/// <summary>The options of the outbox backlog check of <c>WithOutboxBacklogHealthCheck</c> (D434, D435).</summary>
public sealed class BacklogCheckOptions : IValidatableObject
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:BacklogCheck</c>, by default
    /// <c>MsgHatch:BacklogCheck</c>.
    /// </summary>
    public const string SectionKey = "BacklogCheck";

    /// <summary>The name of the registration.</summary>
    [Required]
    public string Name { get; set; } = "msghatch-outbox-backlog";

    /// <summary>The tags of the host. The registration also has the tags <c>msghatch</c> and <c>msghatch-backlog</c>.</summary>
    public IList<string> Tags { get; } = [];

    /// <summary>The time limit of a run, from 1 millisecond to 5 minutes, or null for no limit.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:00.001", "00:05:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan? Timeout { get; set; }

    /// <summary>
    /// The time that the check keeps the counts, from 0 to 5 minutes. 0 turns the cache off. A count reads each pending
    /// message, so the default is 1 minute.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:00", "00:05:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>The greatest age of the oldest due message of a channel with the status <c>Healthy</c>, from 1 minute to 1 day.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan StuckAfter { get; set; } = TimeSpan.FromMinutes(15);

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => HealthCheckTags.Validate(Tags);
}
