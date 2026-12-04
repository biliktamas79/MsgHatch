using System.Text.Json.Serialization;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Data.FileSystem;

/// <summary>
/// The JSON type information of the state row files <c>{channel}/states/{version:D10}.json</c> (D277) and of the registry
/// entry files (section 4.20) and the tenant files (D391), with enum values as strings (D23).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    Converters = [typeof(ChannelIdJsonConverter), typeof(MessageTypeJsonConverter), typeof(TenantIdJsonConverter)])]
[JsonSerializable(typeof(ChannelState))]
[JsonSerializable(typeof(ChannelEntry))]
[JsonSerializable(typeof(MessageTypeEntry))]
[JsonSerializable(typeof(TenantEntry))]
internal sealed partial class FileStoreJsonContext : JsonSerializerContext;
