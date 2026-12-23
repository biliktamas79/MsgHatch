using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;

namespace MsgHatch.Domain.Delivery;

/// <summary>
/// The retry settings of the inbox, of a channel, or of one channel registration (D87). The name of the options is
/// <c>Inbox</c>, the channel name, or the content type of the channel registration.
/// </summary>
public sealed class RetryOptions : IValidatableObject
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329). The section of a name is
    /// <c>{root}:Retry:{Name}</c>, by default <c>MsgHatch:Retry:{Name}</c>.
    /// </summary>
    public const string SectionKey = "Retry";

    /// <summary>The longest <see cref="Expiry"/>. The purge keeps the attachment files for this time and 1 day (D623).</summary>
    internal const string LongestExpiry = "30.00:00:00";

    /// <summary>The maximum number of tries of one message.</summary>
    [Range(1, 100)]
    public int MaxTryCount { get; set; } = 8;

    /// <summary>The delay after the first failed try.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:00.001", "01:00:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan BaseDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>The longest delay between two tries. It is not less than <see cref="BaseDelay"/>.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:01", "7.00:00:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The time after the accept time of the event after which a message is not sent, or null for no expiry (D94). The
    /// options <c>Inbox</c> allow no value, because the time in the inbox counts against this expiry (D142).
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:01", LongestExpiry, ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan? Expiry { get; set; }

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MaxDelay < BaseDelay)
        {
            yield return new ValidationResult(
                $"MaxDelay must be BaseDelay or more. It is {MaxDelay}, and BaseDelay is {BaseDelay}.", [nameof(MaxDelay)]);
        }
    }
}
