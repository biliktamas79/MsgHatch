using System.Text.RegularExpressions;
using MsgHatch.Domain.Delivery;

namespace MsgHatch.Channels.Email.Smtp;

/// <summary>
/// The receipt of the reply to the end of an email (D409). Only the forms that a source confirms give the id of the
/// provider: <c>Ok: queued as {id}</c> of Postfix and Mailpit, and <c>Ok {id}</c> of the SMTP interface of Amazon SES.
/// Each other form gives no id.
/// </summary>
internal static partial class SmtpReplies
{
    public static PublishReceipt ReceiptOf(string? responseText) =>
        new(responseText is not null && ConfirmedForm().Match(responseText) is { Success: true } form ? form.Groups["id"].Value : null)
        {
            ProviderResponse = responseText,
        };

    [GeneratedRegex(@"^(?:[245]\.[0-9]{1,3}\.[0-9]{1,3} )?Ok(?:: queued as | )(?<id>[^\s<>\[\]]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex ConfirmedForm();
}
