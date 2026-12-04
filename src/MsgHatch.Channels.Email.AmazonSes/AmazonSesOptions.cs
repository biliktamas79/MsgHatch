using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace MsgHatch.Channels.Email.AmazonSes;

/// <summary>The settings of the Amazon SES email client (section 4.4).</summary>
public sealed class AmazonSesOptions
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:AmazonSes</c>, by default
    /// <c>MsgHatch:AmazonSes</c>.
    /// </summary>
    public const string SectionKey = "AmazonSes";

    /// <summary>
    /// The sender address of each email with no address of its own, for example <c>noreply@example.com</c>. SES accepts
    /// only 7-bit ASCII in an address, so a domain with other letters must be in Punycode, for example
    /// <c>noreply@xn--plda-bpa.hu</c>.
    /// </summary>
    [Required]
    [EmailAddress]
    [RegularExpression(
        "^[ -~]+$",
        ErrorMessage = "{0} must have only printable 7-bit ASCII characters, because SES accepts only 7-bit ASCII in an address. Write a domain with other letters in Punycode.")]
    public string SenderEmail { get; set; } = string.Empty;

    /// <summary>
    /// The name of the sender, or null for no name. A control character fails the startup validation, because it can start
    /// another header (D385).
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [MaxLength(100)]
    [RegularExpression(@"^\P{Cc}*$", ErrorMessage = "{0} must have no control character, because a control character can start another header (D385).")]
    public string? SenderName { get; set; }

    /// <summary>The AWS region of SES, for example <c>eu-west-1</c>, or null for the region of the AWS SDK configuration.</summary>
    [RegularExpression("^[a-z]{2}(-[a-z]+)+-[0-9]$", ErrorMessage = "{0} must be the system name of an AWS region, for example eu-west-1.")]
    public string? Region { get; set; }

    /// <summary>
    /// The sender address: <c>"{SenderName} &lt;{SenderEmail}&gt;"</c>, or only <see cref="SenderEmail"/> when the name is
    /// empty, or when <see cref="SenderEmail"/> already contains <c>&lt;</c> and <c>&gt;</c>. A name with letters outside
    /// 7-bit ASCII is in the MIME encoded-word syntax of RFC 2047. An ASCII name with a special character is in double
    /// quotes (D385).
    /// </summary>
    internal string SenderAddress =>
        string.IsNullOrWhiteSpace(SenderName) || (SenderEmail.Contains('<', StringComparison.Ordinal) && SenderEmail.Contains('>', StringComparison.Ordinal))
            ? SenderEmail
            : $"{NameOf(SenderName)} <{SenderEmail}>";

    private static string NameOf(string name) =>
        Ascii.IsValid(name) ? DisplayNames.QuotedIfSpecial(name) : EncodedWords.Of(name);
}
