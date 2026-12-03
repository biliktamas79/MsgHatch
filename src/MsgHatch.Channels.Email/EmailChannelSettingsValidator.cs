using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Channels.Email;

/// <summary>
/// Checks the settings of an email route (D77): the settings type, a known format, the feature <c>RichText</c> for the
/// format <see cref="EmailFormat.Html"/>, and the addresses of the lists with the rules of D355: each address is the
/// address only or <c>Name &lt;address&gt;</c> with no <c>@</c> in the name, no address is two times in <c>To</c>,
/// <c>Cc</c>, and <c>Bcc</c>, and these lists have at most 50 addresses together. The subscription manager checks the
/// language (section 4.17), and which recipients allow the lists.
/// </summary>
internal sealed class EmailChannelSettingsValidator : IChannelSettingsValidator
{
    /// <inheritdoc/>
    public ChannelId Channel => EmailChannel.Id;

    /// <inheritdoc/>
    public Error? Validate(ChannelSettings settings, ChannelFeatures features) => settings switch
    {
        not EmailChannelSettings => new Error(Errors.ValidationFailed, "The settings are not email settings."),
        EmailChannelSettings { Format: var format } when !Enum.IsDefined(format) =>
            new Error(Errors.ValidationFailed, $"The email format {format} is not known."),
        EmailChannelSettings { Format: EmailFormat.Html } when !features.HasFlag(ChannelFeatures.RichText) =>
            new Error(Errors.ValidationFailed, "The email format Html needs the feature RichText."),
        EmailChannelSettings email => EmailAddresses.Check(email.To, email.Cc, email.Bcc, email.ReplyTo),
    };
}
