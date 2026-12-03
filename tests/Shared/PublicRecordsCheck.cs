using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// The check of D388 for the test class <c>PublicRecordsUnitTests</c> of each package. A public record with a collection member
/// promises value equality, so its <c>Equals</c> compares the items of the collection: the code of <c>[Equatable]</c>, or a
/// hand-written method. The synthesized <c>Equals</c> of the compiler compares the collection by reference, and carries
/// <see cref="CompilerGeneratedAttribute"/>.
/// </summary>
internal static class PublicRecordsCheck
{
    private const BindingFlags _declaredMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>Gives the full names of the exported records of the package whose <c>Equals</c> compares a collection by reference.</summary>
    /// <param name="package">The name of the assembly of the package.</param>
    /// <returns>The full names, in the order of the types of the assembly.</returns>
    public static string[] WithReferenceEquality(string package) =>
        [.. Assembly.Load(package).GetExportedTypes().Where(IsRecord).Where(HasACollectionField).Where(HasTheSynthesizedEquals).Select(static type => type.FullName!)];

    private static bool IsRecord(Type type) => type.GetMethod("PrintMembers", _declaredMembers) is not null;

    private static bool HasACollectionField(Type type) =>
        type.GetFields(_declaredMembers).Any(static field => field.FieldType != typeof(string) && typeof(IEnumerable).IsAssignableFrom(field.FieldType));

    private static bool HasTheSynthesizedEquals(Type type) =>
        type.GetMethod(nameof(Equals), BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, [type])?.IsDefined(typeof(CompilerGeneratedAttribute)) == true;
}
