using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Identity;

/// <summary>The id of a channel, for example <c>Email</c>. Each channel package defines its own id (D2).</summary>
/// <param name="Name">
/// The name. It has at most 127 characters, contains only ASCII letters, digits, and <c>_</c>, and starts with a letter.
/// An invalid name throws <see cref="ArgumentException"/>. <see cref="Create"/> gives an error instead.
/// </param>
public readonly record struct ChannelId(string Name)
{
    /// <summary>The name.</summary>
    public string Name { get; } = IdentityNames.Validate(Name, "A channel name", nameof(Name));

    /// <summary>Checks a name from outside, for example from an HTTP request or a page (B-8).</summary>
    /// <param name="name">The name, for example <c>Email</c>.</param>
    /// <returns>The id, or <see cref="FailureTypes.ValidationFailed"/> for an invalid name.</returns>
    public static FailureOr<ChannelId> Create(string? name) =>
        IdentityNames.IsValid(name) ? new ChannelId(name) : new Failure(FailureTypes.ValidationFailed, IdentityNames.RuleBrokenBy("A channel name", name));
}
