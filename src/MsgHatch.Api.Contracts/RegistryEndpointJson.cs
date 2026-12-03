using System.Text.Json.Serialization;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The JSON type information of the request and response bodies of the registry endpoints, with camelCase names and
/// enum values as strings (section 4.20). A missing required property, a null value of a property that is not nullable,
/// and an enum value as an integer are invalid JSON, so the endpoint gives 400 for them (D385).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    Converters = [typeof(StrictEnumConverter<ChannelDownReason>), typeof(StrictEnumConverter<ChannelFeatures>), typeof(StrictEnumConverter<ChannelStateKind>)])]
[JsonSerializable(typeof(ChannelEntryRequest))]
[JsonSerializable(typeof(MessageTypeEntryRequest))]
[JsonSerializable(typeof(IReadOnlyList<RegistryChannelResponse>))]
[JsonSerializable(typeof(IReadOnlyList<RegistryMessageTypeResponse>))]
[JsonSerializable(typeof(IReadOnlyList<ChannelStateResponse>))]
[JsonSerializable(typeof(ChannelCheckResponse))]
[JsonSerializable(typeof(ChannelEntryResponse))]
[JsonSerializable(typeof(MessageTypeEntryResponse))]
public sealed partial class RegistryEndpointJson : JsonSerializerContext;
