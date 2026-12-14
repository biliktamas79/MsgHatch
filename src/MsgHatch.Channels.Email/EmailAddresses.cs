using System.Net.Mail;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Channels.Email;

/// <summary>
/// The rules of the addresses of an email (D355, D389). A text is the address only, or <c>Name &lt;address&gt;</c>, as
/// <see cref="MailAddress.TryCreate(string?, out MailAddress?)"/> reads it, with no <c>@</c> in the display name, because
/// <see cref="MailAddress"/> reads the list <c>a@x, b@y</c> as one address with the name <c>a@x,</c>. A display name with a
/// comma or a semicolon is in double quotes, for example <c>"Smith, John" &lt;john@acme.example&gt;</c>, because a
/// provider reads an unquoted comma as the end of an address. A display name has no <c>"</c> or <c>\</c>, because
/// <see cref="MailAddress"/> keeps the backslash of an escaped quote in the name. Two addresses of To, Cc, and Bcc are
/// the same when their address parts are equal with no regard to case. An email has at most 50 addresses in To, Cc, and
/// Bcc together. An error names the list, the position, and the rule of a bad address, but never the address, because an
/// address must not reach a log.
/// </summary>
internal static class EmailAddresses
{
    private const int _maxRecipients = 50;

    public static Failure? Check(
        IReadOnlyList<EmailAddress>? to, IReadOnlyList<EmailAddress>? cc, IReadOnlyList<EmailAddress>? bcc, IReadOnlyList<EmailAddress>? replyTo)
    {
        var (toCount, ccCount, bccCount) = (to?.Count ?? 0, cc?.Count ?? 0, bcc?.Count ?? 0);
        var count = toCount + ccCount + bccCount;
        if (count > _maxRecipients)
        {
            return Invalid(
                $"An email must have at most {_maxRecipients} addresses in To, Cc, and Bcc together. It has {count}: {toCount} in To, {ccCount} in Cc, and {bccCount} in Bcc.");
        }

        var firstPositions = FirstPositionsFor(count);
        return RecipientsError("To", to, firstPositions) ?? RecipientsError("Cc", cc, firstPositions)
            ?? RecipientsError("Bcc", bcc, firstPositions) ?? EmptyError("ReplyTo", replyTo);
    }

    /// <summary>The first position of each address, or null for fewer than 2 addresses, which can have no duplicate.</summary>
    private static Dictionary<string, Position>? FirstPositionsFor(int count) =>
        count < 2 ? null : new Dictionary<string, Position>(count, StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads the address of a route, which is address 1 of To (D351).</summary>
    public static FailureOr<EmailAddress> RouteAddressOf(string text) =>
        ProblemOf(text, out var address, out var name) is { } problem
            ? Invalid($"{new Position("To", 0).Subject} {problem}.")
            : new EmailAddress(address, name);

    public static string? ProblemOf(string? text, out string address, out string? name) =>
        RuleProblemOf(text, out address, out name)
        ?? (IsOnlyTheAddress(text, address, name) || KeepsItsText(address, name) ? null : "must have a display name that reads back unchanged from its text");

    /// <summary>True when the text is the read address with no name, so a second read of the text gives the same address.</summary>
    private static bool IsOnlyTheAddress(string? text, string address, string? name) => name is null && address == text;

    /// <summary>True when the text of the address and the name gives the same address and name.</summary>
    public static bool KeepsItsText(string address, string? name) =>
        RuleProblemOf(TextOf(address, name), out var readAddress, out var readName) is null && readAddress == address && readName == name;

    public static string TextOf(string address, string? name) => name is null ? address : $"{DisplayNames.QuotedIfSpecial(name)} <{address}>";

    private static string? RuleProblemOf(string? text, out string address, out string? name)
    {
        (address, name) = (string.Empty, null);
        if (string.IsNullOrWhiteSpace(text))
        {
            return "must not be empty";
        }

        if (!MailAddress.TryCreate(text, out var read))
        {
            return "must be an address or Name <address>";
        }

        (address, name) = (read.Address, read.DisplayName.Trim() is { Length: > 0 } trimmed ? trimmed : null);
        return name is null ? null
            : name.Contains('@', StringComparison.Ordinal) ? "must have no at sign in its display name"
            : name.AsSpan().ContainsAny('"', '\\') ? "must have no double quote and no backslash in its display name"
            : HasAListSeparatorWithNoQuotes(text, name) ? "must have double quotes around a display name with a comma or a semicolon"
            : null;
    }

    private static Failure? RecipientsError(string list, IReadOnlyList<EmailAddress>? addresses, Dictionary<string, Position>? firstPositions)
    {
        for (var index = 0; index < (addresses?.Count ?? 0); index++)
        {
            var position = new Position(list, index);
            if (addresses![index] is not { } address)
            {
                return Invalid($"{position.Subject} must not be null.");
            }

            if (firstPositions is not null && !firstPositions.TryAdd(address.Address, position))
            {
                return Invalid(
                    $"Each address of To, Cc, and Bcc must be unique, with no regard to case. {position.Subject} is the same as {firstPositions[address.Address].Object}.");
            }
        }

        return null;
    }

    private static Failure? EmptyError(string list, IReadOnlyList<EmailAddress>? addresses)
    {
        for (var index = 0; index < (addresses?.Count ?? 0); index++)
        {
            if (addresses![index] is null)
            {
                return Invalid($"{new Position(list, index).Subject} must not be null.");
            }
        }

        return null;
    }

    private static bool HasAListSeparatorWithNoQuotes(string text, string displayName) =>
        displayName.AsSpan().IndexOfAny(',', ';') >= 0 && !IsQuoted(text.AsSpan(0, Math.Max(text.IndexOf('<', StringComparison.Ordinal), 0)).Trim());

    private static bool IsQuoted(ReadOnlySpan<char> name) => name is ['"', .., '"'];

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);

    /// <summary>The list and the position of an address, which an error names in place of the address.</summary>
    private readonly record struct Position(string List, int Index)
    {
        public string Subject => $"Address {Index + 1} of {List}";

        public string Object => $"address {Index + 1} of {List}";
    }
}
