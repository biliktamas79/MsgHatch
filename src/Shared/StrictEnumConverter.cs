using System.Text.Json.Serialization;

namespace MsgHatch;

/// <summary>
/// Reads and writes an enum value only as its name, so an integer, also an integer in a string, is invalid JSON (H-14,
/// D385). <c>UseStringEnumConverter</c> of the JSON source generation reads an integer too, and a value in
/// <c>Converters</c> wins over it (checked fact).
/// </summary>
/// <typeparam name="TEnum">The enum.</typeparam>
internal sealed class StrictEnumConverter<TEnum>() : JsonStringEnumConverter<TEnum>(namingPolicy: null, allowIntegerValues: false)
    where TEnum : struct, Enum;
