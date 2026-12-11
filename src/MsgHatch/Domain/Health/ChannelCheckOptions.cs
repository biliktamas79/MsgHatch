using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MsgHatch.Domain.Health;

/// <summary>
/// The options of the check of one channel of <c>WithChannelHealthCheck</c> (D434, D435): named options with the name of
/// the channel.
/// </summary>
public sealed class ChannelCheckOptions : IValidatableObject
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:ChannelCheck:{Channel}</c>, by default
    /// <c>MsgHatch:ChannelCheck:{Channel}</c>.
    /// </summary>
    public const string SectionKey = "ChannelCheck";

    /// <summary>The name of the registration, by default <c>msghatch-channel-{Channel}</c>.</summary>
    [Required]
    public string Name { get; set; } = "";

    /// <summary>The tags of the host. The registration also has the tags <c>msghatch</c> and <c>msghatch-channel</c>.</summary>
    public IList<string> Tags { get; } = [];

    /// <summary>The time limit of a run, from 1 millisecond to 5 minutes, or null for no limit.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:00.001", "00:05:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan? Timeout { get; set; }

    /// <summary>The status of a channel that is down for errors: <see cref="HealthStatus.Unhealthy"/> or <see cref="HealthStatus.Degraded"/>.</summary>
    [AllowedValues(HealthStatus.Unhealthy, HealthStatus.Degraded)]
    public HealthStatus DownStatus { get; set; } = HealthStatus.Degraded;

    /// <summary>The time that the check keeps the state that it read, from 0 to 5 minutes. 0 turns the cache off.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:00", "00:05:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The greatest age of a claim of the outbox loop of the channel whose down state the check accepts in place of a store
    /// call, from 0 to 1 hour. 0 turns this off.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:00", "01:00:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan TrafficWindow { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The greatest age of the last answer of the provider of the channel in this process before a run starts a provider
    /// check (D437), from 1 minute to 1 day, or null for no provider check.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan? ProviderCheckAfter { get; set; } = TimeSpan.FromMinutes(5);

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => HealthCheckTags.Validate(Tags);
}
