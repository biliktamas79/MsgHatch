using MsgHatch.Domain.Identity;

namespace MsgHatch.Templates;

/// <summary>
/// The partials of a template engine, for example <c>{% render 'layout' %}</c> of the Liquid engine (D363). A partial is a
/// template of the reserved message type <see cref="Type"/>: its part is the name of the partial, and its kind is the
/// kind of the part that renders it. So the template selector finds a partial with the fallback of D123. A registration
/// of a template engine for a message type with the name <c>Partials</c> fails at startup.
/// </summary>
public static class TemplatePartials
{
    /// <summary>Gets the reserved message type <c>Partials</c> of the partials.</summary>
    public static MessageType Type { get; } = new("Partials");

    /// <summary>Gets whether a name is the name of a partial: ASCII letters, digits, and <c>_</c>, which starts with a letter (D220, D364).</summary>
    /// <param name="name">The name, for example <c>layout</c>.</param>
    /// <returns>True for a valid name.</returns>
    public static bool IsValidName(string? name) => TemplatePartNames.IsValid(name);
}
