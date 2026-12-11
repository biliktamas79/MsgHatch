using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace MsgHatch.Tests.Shared;

/// <summary>
/// Finds each enum and each object type of the bodies of a JSON context. It tells if the context reads an enum from an
/// integer (D385), and if an object type refuses an unknown member (D477).
/// </summary>
internal static class ContractBodyTypes
{
    /// <summary>Gives one row for each enum, in the order of the names, for example <c>"DeliveryStatus reads an integer"</c>.</summary>
    public static IReadOnlyList<string> EnumsOf(JsonSerializerContext context) =>
        [.. TypesOf(context).Where(static pair => pair.Value.IsEnum)
            .Select(pair => $"{pair.Key} {(ReadsAnInteger(context, pair.Value) ? "reads" : "refuses")} an integer")];

    /// <summary>
    /// Gives one row for each object type, in the order of the names, for example
    /// <c>"PauseRequest refuses an unknown member"</c>. The row reads the metadata of the context, so a new body is a new row.
    /// </summary>
    public static IReadOnlyList<string> UnknownMembersOf(JsonSerializerContext context) =>
        [.. TypesOf(context).Select(pair => (pair.Key, Info: context.GetTypeInfo(pair.Value)))
            .Where(static type => type.Info?.Kind == JsonTypeInfoKind.Object && type.Info.Type != typeof(JsonElement))
            .Select(static type => $"{type.Key} {((type.Info!.UnmappedMemberHandling ?? type.Info.Options.UnmappedMemberHandling) == JsonUnmappedMemberHandling.Disallow ? "refuses" : "reads")} an unknown member")];

    /// <summary>
    /// Gives one row for each enum of the bodies of the contexts, in the order of the names, for example
    /// <c>"DeliveryStatus has no value -1"</c>. A response gives -1 for an unknown name, so no enum of a contract has -1 (D549).
    /// </summary>
    public static IReadOnlyList<string> ValueMinus1Of(params JsonSerializerContext[] contexts) =>
        [.. contexts.SelectMany(static context => TypesOf(context).Values).Where(static type => type.IsEnum).Distinct()
            .OrderBy(static type => type.Name, StringComparer.Ordinal)
            .Select(static type => $"{type.Name} {(HasTheValueMinus1(type) ? "has the" : "has no")} value -1")];

    private static bool HasTheValueMinus1(Type type) =>
        Enum.GetValuesAsUnderlyingType(type).Cast<object>().Any(static value => Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture) == -1);

    private static SortedDictionary<string, Type> TypesOf(JsonSerializerContext context)
    {
        var types = new SortedDictionary<string, Type>(StringComparer.Ordinal);
        var seen = new HashSet<Type>();
        foreach (var root in RootsOf(context))
        {
            Walk(context, root, seen, types);
        }

        return types;
    }

    private static IEnumerable<Type> RootsOf(JsonSerializerContext context) =>
        context.GetType().GetCustomAttributesData()
            .Where(static attribute => attribute.AttributeType == typeof(JsonSerializableAttribute))
            .Select(static attribute => (Type)attribute.ConstructorArguments[0].Value!);

    private static void Walk(JsonSerializerContext context, Type type, HashSet<Type> seen, SortedDictionary<string, Type> types)
    {
        var plain = Nullable.GetUnderlyingType(type) ?? type;
        if (!seen.Add(plain))
        {
            return;
        }

        if (plain.IsEnum)
        {
            types[plain.Name] = plain;
            return;
        }

        if (context.GetTypeInfo(plain) is not { } info)
        {
            return;
        }

        types[NameOf(plain)] = plain;

        foreach (var next in info.Properties.Select(static property => property.PropertyType).Append(info.ElementType).Append(info.KeyType))
        {
            if (next is not null)
            {
                Walk(context, next, seen, types);
            }
        }
    }

    private static string NameOf(Type type) =>
        type.IsGenericType ? $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(',', type.GetGenericArguments().Select(NameOf))}>" : type.Name;

    private static bool ReadsAnInteger(JsonSerializerContext context, Type type)
    {
        try
        {
            JsonSerializer.Deserialize("1", context.GetTypeInfo(type)!);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
