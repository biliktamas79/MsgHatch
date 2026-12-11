using System.Collections.Frozen;
using System.Text.Json;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Subscriptions;

/// <summary>
/// Writes and reads the channel settings of a subscription by the content type <c>Settings:{Channel}</c> and its version
/// (D77, D149), as <see cref="MsgHatchJson"/> does for the messages. Each subscription store uses it, also the store of a
/// consumer. It is thread-safe.
/// </summary>
public sealed class ChannelSettingsJson
{
    private const string _settingsPrefix = "Settings:";

    private readonly IContentTypeRegistry _registry;
    private readonly FrozenDictionary<string, ContentTypeEntry> _newestEntries;

    /// <summary>Makes the serializer for the settings entries of a content type registry.</summary>
    /// <param name="registry">The content type registry.</param>
    public ChannelSettingsJson(IContentTypeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
        _newestEntries = registry.Entries
            .Where(static entry => entry.ContentType.StartsWith(_settingsPrefix, StringComparison.Ordinal))
            .GroupBy(static entry => entry.ContentType, StringComparer.Ordinal)
            .ToFrozenDictionary(
                static group => group.Key, static group => group.MaxBy(static entry => entry.Version)!, StringComparer.Ordinal);
    }

    /// <summary>Writes the settings of a channel with the newest version of the content type of that channel.</summary>
    /// <param name="channel">The channel of the subscription.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>
    /// The content type, the version, and the JSON. An unregistered channel, or settings of another type than the settings
    /// type of the channel, give <see cref="FailureTypes.SerializationFailed"/>.
    /// </returns>
    public FailureOr<SerializedSettings> Serialize(ChannelId channel, ChannelSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var contentType = _settingsPrefix + channel.Name;
        return _newestEntries.TryGetValue(contentType, out var entry) && entry.ClrType == settings.GetType()
            ? new SerializedSettings(contentType, entry.Version, JsonSerializer.Serialize(settings, entry.ContentJsonTypeInfo))
            : new Failure(FailureTypes.SerializationFailed, entry is null
                ? $"The channel {channel.Name} has no registered settings type, so the content type {contentType} is unknown. Register the channel with its setup method, which calls AddChannelType."
                : $"The settings of the channel {channel.Name} must have the type {entry.ClrType.Name}. They have the type {settings.GetType().Name}.");
    }

    /// <summary>Reads settings as the registered settings type of their content type and version.</summary>
    /// <param name="contentType">The content type, for example <c>Settings:Email</c>.</param>
    /// <param name="version">The version.</param>
    /// <param name="json">The JSON of the settings.</param>
    /// <returns>
    /// The settings. A version that is newer than the code gives <see cref="FailureTypes.UnsupportedVersion"/>. An unknown
    /// content type, a content type that is not a settings type, or invalid JSON gives <see cref="FailureTypes.SerializationFailed"/>.
    /// The message of a JSON error is only the name of the exception type, with no position: the text of the settings can be
    /// a part of a stored file, so a position in it is not a position in the stored value (D529).
    /// </returns>
    public FailureOr<ChannelSettings> Deserialize(string contentType, int version, string json)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        ArgumentNullException.ThrowIfNull(json);
        if (!_registry.TryFind(contentType, version, out var entry))
        {
            return IsNewerThanTheCode(contentType, version)
                ? new Failure(FailureTypes.UnsupportedVersion, $"The version {version} of {contentType} is newer than the code, which knows versions up to {_newestEntries[contentType].Version}. Update the code to read it.")
                : new Failure(FailureTypes.SerializationFailed, $"The content type registry has no settings type for {contentType} version {version}.");
        }

        try
        {
            return JsonSerializer.Deserialize(json, entry.ContentJsonTypeInfo) is ChannelSettings settings
                ? settings
                : new Failure(FailureTypes.SerializationFailed, $"The settings JSON of {contentType} version {version} must be an object. It is the JSON null.");
        }
        catch (JsonException exception)
        {
            return new Failure(FailureTypes.SerializationFailed, StoreErrorTexts.Of(exception), exception);
        }
    }

    private bool IsNewerThanTheCode(string contentType, int version) =>
        _newestEntries.TryGetValue(contentType, out var newest) && newest.Version < version;
}
