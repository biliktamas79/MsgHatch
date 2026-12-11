using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Channels.SignalR;

/// <summary>
/// Checks the settings of a SignalR route (D77): only the settings type, because each SignalR settings value is valid.
/// The subscription manager checks the language (section 4.17).
/// </summary>
internal sealed class SignalRChannelSettingsValidator : IChannelSettingsValidator
{
    /// <inheritdoc/>
    public ChannelId Channel => SignalRChannel.Id;

    /// <inheritdoc/>
    public Failure? Validate(ChannelSettings settings, ChannelFeatures features) =>
        settings is SignalRChannelSettings
            ? null
            : new Failure(
                FailureTypes.ValidationFailed,
                $"The settings of a SignalR route must be {nameof(SignalRChannelSettings)}. They are {settings?.GetType().Name ?? "null"}.");
}
