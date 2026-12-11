using System.Text.Json.Serialization;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The JSON type information of the response bodies of the registry endpoints, with camelCase names and enum values as
/// strings (section 4.20). The server writes with it, and the client reads with it. A response is tolerant (D549): the read
/// ignores an unknown member, gives -1 for an unknown name of an enum, and leaves an unknown name of a flags value out. A
/// missing required property, a null value of a property that is not nullable, and an enum value as an integer are invalid
/// JSON (D385).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    Converters = [typeof(TolerantEnumConverter<ChannelDownReason>), typeof(TolerantEnumConverter<ChannelFeatures>), typeof(TolerantEnumConverter<ChannelStateKind>)])]
[JsonSerializable(typeof(IReadOnlyList<RegistryChannelResponse>))]
[JsonSerializable(typeof(IReadOnlyList<RegistryMessageTypeResponse>))]
[JsonSerializable(typeof(IReadOnlyList<ChannelStateResponse>))]
[JsonSerializable(typeof(ChannelCheckResponse))]
[JsonSerializable(typeof(ChannelEntryResponse))]
[JsonSerializable(typeof(MessageTypeEntryResponse))]
public sealed partial class RegistryResponseJson : JsonSerializerContext;
