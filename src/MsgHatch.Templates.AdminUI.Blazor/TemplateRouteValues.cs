using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.Management;

namespace MsgHatch.Templates.AdminUI.Blazor;

internal static class TemplateRouteValues
{
    public static FailureOr<TemplateLookup> LookupOf(string typeName, string language, string? companyId, string part, string kindName)
    {
        var type = MessageType.Create(typeName);
        if (type.IsFailure)
        {
            return type.Failure;
        }

        if (KindOf(kindName) is not { } kind)
        {
            return Invalid($"The kind must be {nameof(TemplatePartKind.PlainText)} or {nameof(TemplatePartKind.Html)}. It is {kindName}.");
        }

        var lookup = new TemplateLookup(type.Value, language, string.IsNullOrWhiteSpace(companyId) ? null : companyId, part, kind);
        return TemplateLookupRules.Check(lookup) is { } broken ? broken : lookup;
    }

    private static TemplatePartKind? KindOf(string kindName) => kindName switch
    {
        nameof(TemplatePartKind.PlainText) => TemplatePartKind.PlainText,
        nameof(TemplatePartKind.Html) => TemplatePartKind.Html,
        _ => null,
    };

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);
}
