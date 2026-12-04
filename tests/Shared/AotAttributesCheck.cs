using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// The check of D400 for the test class <c>AotAttributesUnitTests</c> of each package that a dependency blocks from AOT. Each
/// public method of a setup class, a public static class of the package, has <see cref="RequiresUnreferencedCodeAttribute"/>
/// and <see cref="RequiresDynamicCodeAttribute"/>, so a host that runs the trim and AOT analyzers gets IL2026 and IL3050 at
/// its call.
/// </summary>
internal static class AotAttributesCheck
{
    /// <summary>Gives the public methods of the setup classes of the package that do not have both attributes.</summary>
    /// <param name="package">The name of the assembly of the package.</param>
    /// <returns>The names <c>{class}.{method}</c>, in the order of the types of the assembly.</returns>
    public static string[] SetupMethodsWithoutTheAttributes(string package)
    {
        MethodInfo[] methods =
        [
            .. Assembly.Load(package).GetExportedTypes()
                .Where(static type => type is { IsAbstract: true, IsSealed: true })
                .SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)),
        ];
        Assert.NotEmpty(methods);
        return
        [
            .. methods
                .Where(static method => !method.IsDefined(typeof(RequiresUnreferencedCodeAttribute)) || !method.IsDefined(typeof(RequiresDynamicCodeAttribute)))
                .Select(static method => $"{method.DeclaringType!.Name}.{method.Name}"),
        ];
    }
}
