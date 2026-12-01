using System.Text.Json;
using System.Text.Json.Serialization;

namespace MsgHatch.Subscriptions.Caching.Hybrid;

/// <summary>
/// Replaces the default JSON of <see cref="HybridCacheSubscriptionEntry"/>, which writes a subscription but reads its
/// owner back as the default level and its ids as null (D152). It writes an empty object, and reads each object as no
/// entry, so another instance on a distributed cache reads a miss and asks the store. HybridCache serializes each set,
/// also with no distributed cache, and caches nothing when the serializer throws (checked facts of the phase).
/// </summary>
internal sealed class NoDefaultJsonOfTheEntry : JsonConverter<HybridCacheSubscriptionEntry>
{
    public override HybridCacheSubscriptionEntry? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, HybridCacheSubscriptionEntry value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteEndObject();
    }
}
