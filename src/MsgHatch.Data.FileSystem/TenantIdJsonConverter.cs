using System.Text.Json;
using System.Text.Json.Serialization;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Data.FileSystem;

/// <summary>Writes a <see cref="TenantId"/> as its text, because its property <c>Value</c> has no setter.</summary>
internal sealed class TenantIdJsonConverter : JsonConverter<TenantId>
{
    public override TenantId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonNames.Read(reader.GetString(), nameof(TenantId), TenantId.Create);

    public override void Write(Utf8JsonWriter writer, TenantId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
