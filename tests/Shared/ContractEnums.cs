using System.Text.Json;
using System.Text.Json.Serialization;

namespace MsgHatch.Tests.Shared;

/// <summary>Finds each enum of the bodies of a JSON context, and tells if the context reads it from an integer (D385).</summary>
internal static class ContractEnums
{
    /// <summary>Gives one row for each enum, in the order of the names, for example <c>"DeliveryStatus reads an integer"</c>.</summary>
    public static IReadOnlyList<string> Of(JsonSerializerContext context)
    {
        var enums = new SortedDictionary<string, Type>(StringComparer.Ordinal);
        var seen = new HashSet<Type>();
        foreach (var root in RootsOf(context))
        {
            Walk(context, root, seen, enums);
        }

        return [.. enums.Select(pair => $"{pair.Key} {(ReadsAnInteger(context, pair.Value) ? "reads" : "refuses")} an integer")];
    }

    private static IEnumerable<Type> RootsOf(JsonSerializerContext context) =>
        context.GetType().GetCustomAttributesData()
            .Where(static attribute => attribute.AttributeType == typeof(JsonSerializableAttribute))
            .Select(static attribute => (Type)attribute.ConstructorArguments[0].Value!);

    private static void Walk(JsonSerializerContext context, Type type, HashSet<Type> seen, SortedDictionary<string, Type> enums)
    {
        var plain = Nullable.GetUnderlyingType(type) ?? type;
        if (!seen.Add(plain))
        {
            return;
        }

        if (plain.IsEnum)
        {
            enums[plain.Name] = plain;
            return;
        }

        if (context.GetTypeInfo(plain) is not { } info)
        {
            return;
        }

        foreach (var next in info.Properties.Select(static property => property.PropertyType).Append(info.ElementType).Append(info.KeyType))
        {
            if (next is not null)
            {
                Walk(context, next, seen, enums);
            }
        }
    }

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
