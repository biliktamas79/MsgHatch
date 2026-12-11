using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Identity;

/// <summary>The registered name of a kind of notification, for example <c>OrderShipped</c>.</summary>
/// <param name="Name">
/// The name. It has at most 127 characters, contains only ASCII letters, digits, and <c>_</c>, and starts with a letter.
/// An invalid name throws <see cref="ArgumentException"/>. <see cref="Create"/> gives an error instead.
/// </param>
public readonly record struct MessageType(string Name)
{
    /// <summary>The name.</summary>
    public string Name { get; } = IdentityNames.Validate(Name, "A message type name", nameof(Name));

    /// <summary>Checks a name from outside, for example from an HTTP request or a page (B-8).</summary>
    /// <param name="name">The name, for example <c>OrderShipped</c>.</param>
    /// <returns>The id, or <see cref="FailureTypes.ValidationFailed"/> for an invalid name.</returns>
    public static FailureOr<MessageType> Create(string? name) =>
        IdentityNames.IsValid(name) ? new MessageType(name) : new Failure(FailureTypes.ValidationFailed, IdentityNames.RuleBrokenBy("A message type name", name));
}
