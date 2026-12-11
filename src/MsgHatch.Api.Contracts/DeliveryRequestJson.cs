using System.Text.Json.Serialization;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The JSON type information of the request bodies of the delivery endpoints, with camelCase names and enum values as
/// strings (section 4.19, D291). The client writes with it, and the server reads with it. A request is strict (D549): an
/// unknown member, a missing required property, a null value of a property that is not nullable, an unknown name of an
/// enum, and an enum value as an integer are invalid JSON, so the endpoint gives 400 for them (D385, D477).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    Converters = [typeof(StrictEnumConverter<DeliveryStatus>), typeof(StrictEnumConverter<DeliveryTargetKind>)])]
[JsonSerializable(typeof(PauseRequest))]
[JsonSerializable(typeof(PurgeRequest))]
[JsonSerializable(typeof(InboxFilterRequest))]
[JsonSerializable(typeof(OutboxFilterRequest))]
public sealed partial class DeliveryRequestJson : JsonSerializerContext;
