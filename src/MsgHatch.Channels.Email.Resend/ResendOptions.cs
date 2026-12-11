using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;

namespace MsgHatch.Channels.Email.Resend;

/// <summary>The settings of the Resend email client.</summary>
public sealed class ResendOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:Resend</c>, by default
    /// <c>MsgHatch:Resend</c>.
    /// </summary>
    public const string SectionKey = "Resend";

    /// <summary>The API key of Resend, for example <c>re_123</c>. A key with the permission "sending access" is enough.</summary>
    [Required]
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// The sender address of each email with no address of its own, for example <c>noreply@example.com</c>. Its domain must
    /// be verified in Resend. The test sender <c>onboarding@resend.dev</c> needs no verified domain, and reaches only the
    /// test addresses of Resend and the address of the Resend account.
    /// </summary>
    [Required]
    [EmailAddress]
    public string SenderEmail { get; set; } = string.Empty;

    /// <summary>
    /// The name of the sender, or null for no name. A control character fails the startup validation, because it can start
    /// another header (D385).
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [MaxLength(100)]
    [RegularExpression(@"^\P{Cc}*$", ErrorMessage = "{0} must have no control character, because a control character can start another header (D385).")]
    public string? SenderName { get; set; }

    /// <summary>The time limit of one request to Resend, from 1 second to 5 minutes. The default is 30 seconds.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:01", "00:05:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The sender address: <c>"{SenderName} &lt;{SenderEmail}&gt;"</c>, or only <see cref="SenderEmail"/> when the name is
    /// empty, or when <see cref="SenderEmail"/> already contains <c>&lt;</c> and <c>&gt;</c>. A name with a special
    /// character is in double quotes (D385).
    /// </summary>
    internal string SenderAddress =>
        string.IsNullOrWhiteSpace(SenderName) || (SenderEmail.Contains('<', StringComparison.Ordinal) && SenderEmail.Contains('>', StringComparison.Ordinal))
            ? SenderEmail
            : $"{DisplayNames.QuotedIfSpecial(SenderName)} <{SenderEmail}>";
}
