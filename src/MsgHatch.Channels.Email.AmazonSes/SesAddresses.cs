using System.Globalization;
using System.Text;

namespace MsgHatch.Channels.Email.AmazonSes;

/// <summary>
/// An address of an email in the form that SES accepts (D355). SES accepts only 7-bit ASCII, so a display name with other
/// letters is in the encoded-word syntax of RFC 2047, and a domain with other letters is in Punycode (RFC 3492). The
/// client reads the name and the address of each <see cref="EmailAddress"/> with no new parse (D389). An ASCII address,
/// and an address whose domain has no Punycode, stay as their text, and SES refuses the second.
/// </summary>
internal static class SesAddresses
{
    public static string Of(EmailAddress value) =>
        IsAscii(value) || AsciiAddressOf(value.Address) is not { } ascii ? value.ToString()
        : value.Name is not { } name ? ascii
        : Ascii.IsValid(name) ? $"{DisplayNames.Quoted(name)} <{ascii}>"
        : $"{EncodedWords.Of(name)} <{ascii}>";

    public static List<string>? Of(IReadOnlyList<EmailAddress>? addresses) => addresses is null ? null : [.. addresses.Select(Of)];

    private static bool IsAscii(EmailAddress value) => Ascii.IsValid(value.Address) && (value.Name is null || Ascii.IsValid(value.Name));

    private static string? AsciiAddressOf(string address)
    {
        var at = address.LastIndexOf('@');
        try
        {
            return $"{address[..at]}@{new IdnMapping().GetAscii(address[(at + 1)..])}";
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
