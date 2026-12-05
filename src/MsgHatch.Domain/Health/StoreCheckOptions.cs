using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MsgHatch.Domain.Health;

/// <summary>
/// The options of the inbox store check of <c>WithInboxStoreHealthCheck</c> and of the outbox store check of
/// <c>WithOutboxStoreHealthCheck</c> (D434, D435): named options with the names <c>Inbox</c> and <c>Outbox</c>.
/// </summary>
public sealed class StoreCheckOptions : IValidatableObject
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:StoreCheck:Inbox</c> and
    /// <c>{root}:StoreCheck:Outbox</c>, by default <c>MsgHatch:StoreCheck:Inbox</c> and <c>MsgHatch:StoreCheck:Outbox</c>.
    /// </summary>
    public const string SectionKey = "StoreCheck";

    /// <summary>The name of the registration, by default <c>msghatch-inbox-store</c> or <c>msghatch-outbox-store</c>.</summary>
    [Required]
    public string Name { get; set; } = "";

    /// <summary>The tags of the host. The registration also has the tags <c>msghatch</c> and <c>msghatch-store</c>.</summary>
    public IList<string> Tags { get; } = [];

    /// <summary>The time limit of a run, from 1 millisecond to 5 minutes, or null for no limit.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:00.001", "00:05:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan? Timeout { get; set; }

    /// <summary>
    /// The status when the store fails in the system storage, throws, or does not answer within <see cref="Timeout"/>:
    /// <see cref="HealthStatus.Unhealthy"/> or <see cref="HealthStatus.Degraded"/>.
    /// </summary>
    [AllowedValues(HealthStatus.Unhealthy, HealthStatus.Degraded)]
    public HealthStatus FailureStatus { get; set; } = HealthStatus.Unhealthy;

    /// <summary>The time that the check keeps the result of the store, from 0 to 5 minutes. 0 turns the cache off.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:00", "00:05:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The greatest age of a successful claim of a dispatch loop of the store that the check accepts in place of a store
    /// call, from 0 to 1 hour. 0 turns this off.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:00", "01:00:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan TrafficWindow { get; set; } = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => HealthCheckTags.Validate(Tags);
}
