using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Routing;

/// <summary>
/// The stateless rules of a registry entry (section 4.20, D171, D285). A rule that fails gives
/// <see cref="FailureTypes.ValidationFailed"/>. The rules need no registry, so a client runs them before a call (D234). The check
/// that each disabled channel is a channel of the message type needs the registry, so the stored registry runs it after
/// the rules.
/// </summary>
public static class RegistryEntryRules
{
    private const int _maxDisplayNameLength = 200;
    private const int _maxDescriptionLength = 2000;

    /// <summary>Checks the channel, which is not <c>default(ChannelId)</c> (D385), and the display name, the description, and the revision of a channel entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Null for a valid entry, or the error of the first rule that fails.</returns>
    /// <exception cref="ArgumentNullException">The entry is null.</exception>
    public static Failure? Check(ChannelEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Channel.Name is null ? DefaultId() : CheckCommon(entry.DisplayName, entry.Description, entry.Revision);
    }

    /// <summary>
    /// Checks the display name, the description, and the revision of a message type entry, and that
    /// <see cref="MessageTypeEntry.DisabledChannels"/> is not null and has each channel one time. The message type and each
    /// disabled channel are not the default of their id type (D385).
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Null for a valid entry, or the error of the first rule that fails.</returns>
    /// <exception cref="ArgumentNullException">The entry is null.</exception>
    public static Failure? Check(MessageTypeEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Type.Name is null ? DefaultId()
            : CheckCommon(entry.DisplayName, entry.Description, entry.Revision) ?? CheckDisabledChannels(entry.DisabledChannels);
    }

    private static Failure? CheckCommon(string? displayName, string? description, int revision) =>
        CheckText(displayName, nameof(ChannelEntry.DisplayName), _maxDisplayNameLength)
        ?? CheckText(description, nameof(ChannelEntry.Description), _maxDescriptionLength)
        ?? (revision < 0 ? Invalid($"Revision must be the expected revision, 0 or more. It is {revision}.") : null);

    private static Failure? CheckText(string? text, string name, int maxLength) =>
        text is null ? null
        : string.IsNullOrWhiteSpace(text) ? Invalid($"{name} must be null or have a character that is not white space. It has only white space.")
        : text.Length > maxLength ? Invalid($"{name} must have at most {maxLength} characters. It has {text.Length}.")
        : null;

    private static Failure? CheckDisabledChannels(IReadOnlyList<ChannelId>? disabledChannels) =>
        disabledChannels is null ? Invalid("DisabledChannels must not be null. Give an empty list for no disabled channel.")
        : DuplicateOf(disabledChannels) is { } duplicate
            ? Invalid($"DisabledChannels must have each channel one time. It has the channel {duplicate.Name ?? "default(ChannelId)"} more than one time.")
        : disabledChannels.Any(static channel => channel.Name is null) ? DefaultId()
        : null;

    private static ChannelId? DuplicateOf(IReadOnlyList<ChannelId> channels) =>
        channels.GroupBy(static channel => channel).FirstOrDefault(static group => group.Count() > 1)?.Key;

    private static Failure DefaultId() =>
        Invalid("The channel, the message type, and each disabled channel of an entry must not be the default of its id type (D385). Make each id with Create.");

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);
}
