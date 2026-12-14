using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace MsgHatch.Domain.DependencyInjection;

/// <summary>The core settings of MsgHatch.</summary>
public sealed class MsgHatchOptions : IValidatableObject
{
    /// <summary>
    /// The default root of all configuration sections of MsgHatch (D328, D329). The parameter <c>configSectionPath</c> of
    /// <c>AddMsgHatch</c> replaces it. The options of this class bind from the root.
    /// </summary>
    public const string DefaultSectionKey = "MsgHatch";

    /// <summary>The language when no other rule gives one. The name must have no underscore, and must equal the name of a predefined culture of <see cref="CultureInfo"/>, as in <c>en</c> or <c>hu-HU</c> (D576).</summary>
    [Required]
    public string DefaultLanguage { get; set; } = "en";

    /// <summary>Adds or removes all logging wrappers (D35).</summary>
    public bool EnableLogging { get; set; } = true;

    /// <summary>
    /// The roles of the host (D105). The default is both roles, for a host with one process. <see cref="MsgHatchRoles.None"/> is
    /// for a host that only calls the API clients, and registers no message type (D230).
    /// </summary>
    public MsgHatchRoles Roles { get; set; } = MsgHatchRoles.Consumer | MsgHatchRoles.Publisher;

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(DefaultLanguage) && !CultureNames.IsKnown(DefaultLanguage))
        {
            yield return new ValidationResult(
                CultureNames.OtherSpellingOf(DefaultLanguage) is { } spelling
                    ? $"DefaultLanguage must be spelled as the name of its culture: {spelling}. It is '{DefaultLanguage}'."
                    : $"DefaultLanguage must be the name of a predefined culture of CultureInfo, for example en or de-AT. It is '{DefaultLanguage}'. A host with InvariantGlobalization has no predefined culture, because MsgHatch needs the ICU culture data: set InvariantGlobalization to false in the project of the host.",
                [nameof(DefaultLanguage)]);
        }
    }
}
