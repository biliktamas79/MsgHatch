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
/// in To, Cc, and Bcc together. An error names the list, the position, and the rule of a bad address, but never the
/// address, because an address must not reach a log.
/// </summary>
internal static class EmailAddresses
{
    private const int _maxRecipients = 50;

    public static Error? Check(IReadOnlyList<string>? to, IReadOnlyList<string>? cc, IReadOnlyList<string>? bcc, IReadOnlyList<string>? replyTo)
    {
        var (toCount, ccCount, bccCount) = (to?.Count ?? 0, cc?.Count ?? 0, bcc?.Count ?? 0);
        var count = toCount + ccCount + bccCount;
        if (count > _maxRecipients)
        {
            return Invalid(
                $"An email has {count} addresses in To, Cc, and Bcc together: {toCount} in To, {ccCount} in Cc, and {bccCount} in Bcc. The limit is {_maxRecipients}.");
        }

        var firstPositions = new Dictionary<string, Position>(count, StringComparer.OrdinalIgnoreCase);
        return RecipientsError("To", to, firstPositions) ?? RecipientsError("Cc", cc, firstPositions)
            ?? RecipientsError("Bcc", bcc, firstPositions) ?? FormatError("ReplyTo", replyTo);
    }

    public static bool IsValid(string? text) => ProblemOf(text, out _) is null;

    private static Error? RecipientsError(string list, IReadOnlyList<string>? addresses, Dictionary<string, Position> firstPositions)
    {
        for (var index = 0; index < (addresses?.Count ?? 0); index++)
        {
            var position = new Position(list, index);
            if (ProblemOf(addresses![index], out var address) is { } problem)
            {
                return Invalid($"{position.Subject} {problem}.");
            }

            if (!firstPositions.TryAdd(address!.Address, position))
            {
                return Invalid($"{position.Subject} is the same as {firstPositions[address.Address].Object}, with no regard to case.");
            }
        }

        return null;
    }

    private static Error? FormatError(string list, IReadOnlyList<string>? addresses)
    {
        for (var index = 0; index < (addresses?.Count ?? 0); index++)
        {
            if (ProblemOf(addresses![index], out _) is { } problem)
            {
                return Invalid($"{new Position(list, index).Subject} {problem}.");
            }
        }

        return null;
    }

    private static string? ProblemOf(string? text, out MailAddress? address)
    {
        address = null;
        return string.IsNullOrWhiteSpace(text) ? "is empty"
            : !MailAddress.TryCreate(text, out address) ? "is not an address or Name <address>"
            : address.DisplayName.Contains('@', StringComparison.Ordinal) ? "has an at sign in its display name"
            : HasAListSeparatorWithNoQuotes(text, address.DisplayName) ? "has a comma or a semicolon in its display name with no double quotes around the name"
            : null;
    }

    private static bool HasAListSeparatorWithNoQuotes(string text, string displayName) =>
        displayName.AsSpan().IndexOfAny(',', ';') >= 0 && !IsQuoted(text.AsSpan(0, Math.Max(text.IndexOf('<', StringComparison.Ordinal), 0)).Trim());

    private static bool IsQuoted(ReadOnlySpan<char> name) => name is ['"', .., '"'];

    private static Error Invalid(string message) => new(Errors.ValidationFailed, message);

    /// <summary>The list and the position of an address, which an error names in place of the address.</summary>
    private readonly record struct Position(string List, int Index)
    {
        public string Subject => $"Address {Index + 1} of {List}";

        public string Object => $"address {Index + 1} of {List}";
    }
}
