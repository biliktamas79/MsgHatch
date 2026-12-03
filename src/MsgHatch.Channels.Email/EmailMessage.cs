namespace MsgHatch.Channels.Email;

/// <summary>
/// The channel envelope of an email: the rendered email, with no copy of the payload (D17). It has at least one body.
/// Each address is the address only, or <c>Name &lt;address&gt;</c>, as text (D355).
/// </summary>
/// <param name="To">The addresses of the recipients, at least one (D353).</param>
/// <param name="Subject">The subject.</param>
/// <param name="HtmlBody">The html body, or null.</param>
/// <param name="TextBody">The text body, or null.</param>
/// <param name="From">The sender address, or null for the sender of the email client.</param>
/// <param name="Cc">The copy addresses, or null.</param>
/// <param name="Bcc">The blind copy addresses, or null.</param>
/// <param name="ReplyTo">The addresses of a reply, or null for the sender.</param>
[Equatable]
public sealed partial record EmailMessage(
    [property: SequenceEquality] IReadOnlyList<string> To, string Subject, string? HtmlBody, string? TextBody = null,
    string? From = null, [property: SequenceEquality] IReadOnlyList<string>? Cc = null, [property: SequenceEquality] IReadOnlyList<string>? Bcc = null,
    [property: SequenceEquality] IReadOnlyList<string>? ReplyTo = null);
