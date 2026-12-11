using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Channels.Email;

/// <summary>
/// Checks the settings of an email route (D77): the settings type, a known format, the feature <c>RichText</c> for the
/// format <see cref="EmailFormat.Html"/>, and the lists with the rules of D355: no item of a list is null, no address is
/// two times in <c>To</c>, <c>Cc</c>, and <c>Bcc</c>, and these lists have at most 50 addresses together. Each
/// <see cref="EmailAddress"/> checks its own form when it is made (D389), but the JSON converter gets no call for a null
/// item. The subscription manager checks the
/// language (section 4.17), and which recipients allow the lists.
/// </summary>
internal sealed class EmailChannelSettingsValidator : IChannelSettingsValidator
{
    /// <inheritdoc/>
    public ChannelId Channel => EmailChannel.Id;

    /// <inheritdoc/>
    public Failure? Validate(ChannelSettings settings, ChannelFeatures features) => settings switch
    {
        not EmailChannelSettings => new Failure(
            FailureTypes.ValidationFailed, $"The settings of an email route must be {nameof(EmailChannelSettings)}. They are {settings?.GetType().Name ?? "null"}."),
        EmailChannelSettings { Format: var format } when !Enum.IsDefined(format) =>
            new Failure(FailureTypes.ValidationFailed, $"The email format must be Html or PlainText. It is {format}."),
        EmailChannelSettings { Format: EmailFormat.Html } when !features.HasFlag(ChannelFeatures.RichText) =>
            new Failure(
                FailureTypes.ValidationFailed,
                $"The email format Html must have a channel with the feature RichText. The features of the channel are {features}. Use the format PlainText, or give the channel the feature RichText."),
        EmailChannelSettings email => EmailAddresses.Check(email.To, email.Cc, email.Bcc, email.ReplyTo),
    };
}
