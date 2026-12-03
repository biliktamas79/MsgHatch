using System.Reflection;

namespace MsgHatch.Domain.Tests.Unit.TestTypes;

/// <summary>The rule of D380 for the exported types of a package: a part that only a setup method builds is not public.</summary>
public static class PublicSurface
{
    private static readonly string[] _partNames =
        ["OptionsValidator", "ChannelSettingsValidator", "Composer", "Transport", "DispatchSignal", "DispatchStore"];

    /// <summary>
    /// The names of the exported classes of the assembly that are an options validator, a settings validator, a composer,
    /// a transport, a dispatch signal, or a dispatch store, by the end of the name, with no arity of a generic type.
    /// </summary>
    public static string[] SetupPartsOf(Assembly assembly) =>
        [
            .. assembly.GetExportedTypes()
                .Where(static type => type is { IsClass: true, IsAbstract: false })
                .Select(static type => type.Name.Split('`')[0])
                .Where(static name => _partNames.Any(part => name.EndsWith(part, StringComparison.Ordinal)))
                .Order(StringComparer.Ordinal),
        ];
}
