using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;

namespace MsgHatch.Channels.Email.Smtp;

/// <summary>The settings of the SMTP email client (D403 to D408).</summary>
public sealed class SmtpOptions : IValidatableObject
{
    /// <summary>
    /// The key of the section under the root of <c>AddMsgHatch</c> (D329): <c>{root}:Smtp</c>, by default
    /// <c>MsgHatch:Smtp</c>.
    /// </summary>
    public const string SectionKey = "Smtp";

    /// <summary>The name or the address of the SMTP server, for example <c>smtp.office365.com</c>.</summary>
    [Required]
    public string Host { get; set; } = string.Empty;

    /// <summary>
    /// The port of the SMTP server. The setup sets an empty port to 587 for <see cref="SmtpTls.StartTls"/>, 465 for
    /// <see cref="SmtpTls.Implicit"/>, and 25 for <see cref="SmtpTls.None"/>.
    /// </summary>
    [Range(1, 65535)]
    public int? Port { get; set; }

    /// <summary>The TLS of the connection (D404). The default is <see cref="SmtpTls.StartTls"/>.</summary>
    public SmtpTls Tls { get; set; } = SmtpTls.StartTls;

    /// <summary>The user name of the login, or null for no login. A login needs TLS (D404).</summary>
    public string? UserName { get; set; }

    /// <summary>The password of the login, or null. Keep it in a secret store, not in <c>appsettings.json</c>.</summary>
    public string? Password { get; set; }

    /// <summary>
    /// The SHA-256 thumbprint of one certificate of the server as 64 hexadecimal characters, or null (D405). The client
    /// then also accepts that certificate when the trust store of the operating system or the host name does not accept it.
    /// </summary>
    [RegularExpression("^[0-9A-Fa-f]{64}$", ErrorMessage = "{0} must be the SHA-256 thumbprint of a certificate as 64 hexadecimal characters (D405).")]
    public string? ServerCertificateThumbprint { get; set; }

    /// <summary>The sender address of each email with no address of its own, for example <c>noreply@example.com</c>.</summary>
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

    /// <summary>The read timeout and the write timeout of each command, from 1 second to 5 minutes. The default is 30 seconds.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:01", "00:05:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The most open connections of the client, from 1 to 100 (D406). The default is 2.</summary>
    [Range(1, 100)]
    public int MaxConnections { get; set; } = 2;

    /// <summary>
    /// The time with no send after which the client closes a connection with QUIT at its next take, from 1 second to
    /// 10 minutes (D406). The default is 30 seconds.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The source-generated validator checks this rule with its own copy of the attribute, with no reflection.")]
    [Range(typeof(TimeSpan), "00:00:01", "00:10:00", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The sender address: <c>"{SenderName} &lt;{SenderEmail}&gt;"</c>, or only <see cref="SenderEmail"/> when the name is
    /// empty, or when <see cref="SenderEmail"/> already contains <c>&lt;</c> and <c>&gt;</c>. A name with a special
    /// character is in double quotes (D385).
    /// </summary>
    internal bool HasTokenSource { get; set; }

    internal string SenderAddress =>
        string.IsNullOrWhiteSpace(SenderName) || (SenderEmail.Contains('<', StringComparison.Ordinal) && SenderEmail.Contains('>', StringComparison.Ordinal))
            ? SenderEmail
            : $"{DisplayNames.QuotedIfSpecial(SenderName)} <{SenderEmail}>";

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (UserName is not null && Tls == SmtpTls.None)
        {
            yield return new ValidationResult(
                $"{nameof(UserName)} must be empty with {nameof(Tls)} {nameof(SmtpTls.None)}, because the password then crosses the network as plain text. Set {nameof(Tls)} to {nameof(SmtpTls.StartTls)} or {nameof(SmtpTls.Implicit)} (D404).",
                [nameof(UserName)]);
        }

        if (UserName is null && (Password is not null || HasTokenSource))
        {
            yield return new ValidationResult(
                $"{nameof(UserName)} must have a value with {(HasTokenSource ? $"the {nameof(ISmtpAccessTokenSource)} of UseSmtp<TTokenSource>" : nameof(Password))} (D408).",
                [nameof(UserName)]);
        }

        if (HasTokenSource && Password is not null)
        {
            yield return new ValidationResult(
                $"{nameof(Password)} must be empty with the {nameof(ISmtpAccessTokenSource)} of UseSmtp<TTokenSource>, because the login uses the access token (D408).",
                [nameof(Password)]);
        }

        if (!HasTokenSource && UserName is not null && Password is null)
        {
            yield return new ValidationResult(
                $"{nameof(Password)} must have a value with {nameof(UserName)}, or the setup must call UseSmtp<TTokenSource> for a login with an access token (D408).",
                [nameof(Password)]);
        }
    }
}
