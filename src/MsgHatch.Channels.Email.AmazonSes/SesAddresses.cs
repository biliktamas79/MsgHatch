using System.Globalization;
using System.Net.Mail;
using System.Text;

namespace MsgHatch.Channels.Email.AmazonSes;

/// <summary>
/// An address of an email in the form that SES accepts (D355). SES accepts only 7-bit ASCII, so a display name with other
/// letters is in the encoded-word syntax of RFC 2047, and a domain with other letters is in Punycode (RFC 3492). An ASCII
/// address, and a text that is not an address, stay as they are, and SES refuses the second.
/// </summary>
internal static class SesAddresses
{
    public static string Of(string text) =>
        Ascii.IsValid(text) || !MailAddress.TryCreate(text, out var address) || AsciiAddressOf(address) is not { } ascii ? text
        : address.DisplayName.Length == 0 ? ascii
        : Ascii.IsValid(address.DisplayName) ? $"{QuotedName(address.DisplayName)} <{ascii}>"
        : $"{EncodedWords.Of(address.DisplayName)} <{ascii}>";

    public static List<string>? Of(IReadOnlyList<string>? addresses) => addresses is null ? null : [.. addresses.Select(Of)];

    private static string? AsciiAddressOf(MailAddress address)
    {
        try
        {
            return $"{address.User}@{new IdnMapping().GetAscii(address.Host)}";
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string QuotedName(string name) =>
        $"\"{name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
}
