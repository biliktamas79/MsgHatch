using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MsgHatch;

/// <summary>
/// Reads an enum value of a response tolerantly (D549). A name that the enum has gives its value. An unknown name of an
/// enum with no <see cref="FlagsAttribute"/> gives -1, which no enum of a contract has. An unknown name in the value of a
/// <see cref="FlagsAttribute"/> enum is left out, and the known names stay. An integer, also an integer in a string, is
/// invalid JSON. It writes a value as <c>StrictEnumConverter&lt;TEnum&gt;</c> does, so a value with no name is invalid
/// JSON. A source-generated context applies a converter of its <c>Converters</c> only with its own options (checked fact),
/// so the traffic hub puts this converter on the enum member of its body (D564).
/// </summary>
/// <typeparam name="TEnum">The enum.</typeparam>
internal sealed class TolerantEnumConverter<TEnum> : JsonConverterFactory
    where TEnum : struct, Enum
{
    private static readonly JsonStringEnumConverter<TEnum> _names = new(namingPolicy: null, allowIntegerValues: false);

    public override bool CanConvert(Type typeToConvert) => typeToConvert == typeof(TEnum);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        new Converter((JsonConverter<TEnum>)_names.CreateConverter(typeToConvert, options));

    private sealed class Converter(JsonConverter<TEnum> names) : JsonConverter<TEnum>
    {
        private static readonly bool _isFlags = typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false);
        private static readonly TEnum _unknown = (TEnum)Enum.ToObject(typeof(TEnum), -1);

        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String)
            {
                return names.Read(ref reader, typeToConvert, options);
            }

            var known = reader;
            try
            {
                return names.Read(ref known, typeToConvert, options);
            }
            catch (JsonException) when (reader.GetString() is { } text && !HasAnInteger(text))
            {
                return _isFlags ? KnownFlagsOf(text) : _unknown;
            }
        }

        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) => names.Write(writer, value, options);

        private static string[] NamesOf(string text) => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        private static bool HasAnInteger(string text) => NamesOf(text).Any(static name => char.IsAsciiDigit(name[0]) || name[0] is '-' or '+');

        private static TEnum KnownFlagsOf(string text)
        {
            ulong flags = 0;
            foreach (var name in NamesOf(text))
            {
                if (Enum.TryParse<TEnum>(name, ignoreCase: true, out var flag))
                {
                    flags |= Convert.ToUInt64(flag, CultureInfo.InvariantCulture);
                }
            }

            return (TEnum)Enum.ToObject(typeof(TEnum), flags);
        }
    }
}
