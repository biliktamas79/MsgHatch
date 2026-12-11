using System.Reflection;
using System.Runtime.CompilerServices;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// The check of D548 for the test class <c>InitRecordsUnitTests</c> of each package. A record that a host or a store builds
/// has <c>init</c> properties and no public constructor with a parameter. A member with no default is <c>required</c>, and a
/// member with a default is not.
/// </summary>
internal static class InitRecordsCheck
{
    /// <summary>Gives the rule that the record breaks, or an empty list when it has the form of D548.</summary>
    /// <param name="package">The name of the assembly of the package.</param>
    /// <param name="fullName">The full name of the record.</param>
    /// <param name="optionalMembers">The names of the members that have a default.</param>
    /// <returns>The broken rules, each with the name of the record and of the member.</returns>
    public static string[] Violations(string package, string fullName, string[] optionalMembers)
    {
        var type = Assembly.Load(package).GetType(fullName) ?? throw new InvalidOperationException($"The package has no type {fullName}.");
        var properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
        return
        [
            .. type.GetConstructors().Where(static constructor => constructor.GetParameters().Length > 0).Select(_ => $"{fullName} has a public constructor with a parameter."),
            .. properties.Where(static property => !IsInitOnly(property)).Select(property => $"{fullName}.{property.Name} is not an init property."),
            .. properties.Where(property => property.IsDefined(typeof(RequiredMemberAttribute)) == optionalMembers.Contains(property.Name))
                .Select(property => $"{fullName}.{property.Name} must{(optionalMembers.Contains(property.Name) ? " not" : "")} be required."),
            .. optionalMembers.Except(properties.Select(static property => property.Name)).Select(name => $"{fullName} has no member {name}."),
        ];
    }

    private static bool IsInitOnly(PropertyInfo property) =>
        property.SetMethod?.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)) == true;
}
