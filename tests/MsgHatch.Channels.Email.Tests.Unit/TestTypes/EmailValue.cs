namespace MsgHatch.Channels.Email.Tests.Unit.TestTypes;

/// <summary>
/// An email with its address lists as text, so that two emails with equal lists are equal. A record compares its list
/// members by reference. Each list keeps its order, and a null list differs from an empty list.
/// </summary>
public readonly record struct EmailValue(
    string To, string Subject, string? HtmlBody, string? TextBody, string? From, string? Cc, string? Bcc, string? ReplyTo)
{
    public static EmailValue Of(EmailMessage email) =>
        new(Joined(email.To)!, email.Subject, email.HtmlBody, email.TextBody, email.From?.ToString(), Joined(email.Cc), Joined(email.Bcc), Joined(email.ReplyTo));

    private static string? Joined(IReadOnlyList<EmailAddress>? addresses) => addresses is null ? null : string.Join(" | ", addresses);
}
