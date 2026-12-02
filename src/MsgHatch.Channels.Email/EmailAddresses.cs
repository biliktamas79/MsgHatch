using System.Net.Mail;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The rules of the addresses of an email (D355). An address is the address only, or <c>Name &lt;address&gt;</c>, as
/// <see cref="MailAddress.TryCreate(string?, out MailAddress?)"/> reads it, with no <c>@</c> in the display name, because
/// <see cref="MailAddress"/> reads the list <c>a@x, b@y</c> as one address with the name <c>a@x,</c>. A display name with a
/// comma or a semicolon is in double quotes, for example <c>"Smith, John" &lt;john@acme.example&gt;</c>, because a
/// provider reads an unquoted comma as the end of an address. Two addresses of To,
/// Cc, and Bcc are the same when their address parts are equal with no regard to case. An email has at most 50 addresses
/// in To, Cc, and Bcc together. An error names no address, because an address must not reach a log.
/// </summary>
internal static class EmailAddresses
{
    private const int _maxRecipients = 50;

    public static Error? Check(IReadOnlyList<string>? to, IReadOnlyList<string>? cc, IReadOnlyList<string>? bcc, IReadOnlyList<string>? replyTo)
    {
        var count = (to?.Count ?? 0) + (cc?.Count ?? 0) + (bcc?.Count ?? 0);
        if (count > _maxRecipients)
        {
            return Invalid($"An email has at most {_maxRecipients} addresses in To, Cc, and Bcc together.");
        }

        var recipients = new HashSet<string>(count, StringComparer.OrdinalIgnoreCase);
        return RecipientsError(to, recipients) ?? RecipientsError(cc, recipients) ?? RecipientsError(bcc, recipients) ?? FormatError(replyTo);
    }

    public static bool IsValid(string? text) => TryRead(text, out _);

    private static Error? RecipientsError(IReadOnlyList<string>? addresses, HashSet<string> recipients)
    {
        foreach (var text in addresses ?? [])
        {
            if (!TryRead(text, out var address))
            {
                return NotAnAddress();
            }

            if (!recipients.Add(address.Address))
            {
                return Invalid("An address is two times in To, Cc, and Bcc.");
            }
        }

        return null;
    }

    private static Error? FormatError(IReadOnlyList<string>? addresses)
    {
        foreach (var text in addresses ?? [])
        {
            if (!IsValid(text))
            {
                return NotAnAddress();
            }
        }

        return null;
    }

    private static bool TryRead(string? text, out MailAddress address) =>
        MailAddress.TryCreate(text, out address!) && !address.DisplayName.Contains('@', StringComparison.Ordinal)
        && !HasAListSeparatorWithNoQuotes(text!, address.DisplayName);

    private static bool HasAListSeparatorWithNoQuotes(string text, string displayName) =>
        displayName.AsSpan().IndexOfAny(',', ';') >= 0 && !IsQuoted(text.AsSpan(0, Math.Max(text.IndexOf('<', StringComparison.Ordinal), 0)).Trim());

    private static bool IsQuoted(ReadOnlySpan<char> name) => name is ['"', .., '"'];

    private static Error NotAnAddress() =>
        Invalid("An address is not an address or Name <address>, its name has @, or its name has a comma or a semicolon with no quotes.");

    private static Error Invalid(string message) => new(Errors.ValidationFailed, message);
}
