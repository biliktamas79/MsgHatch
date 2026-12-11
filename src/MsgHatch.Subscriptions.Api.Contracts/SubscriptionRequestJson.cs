using System.Text.Json.Serialization;

namespace MsgHatch.Subscriptions.Api.Contracts;

/// <summary>
/// The JSON type information of the request bodies of the subscription endpoints, with camelCase names and enum values as
/// strings (section 4.17). The client writes with it, and the server reads with it. A request is strict (D549): an unknown
/// member, a missing required property, a null value of a property that is not nullable, an unknown name of an enum, and an
/// enum value as an integer are invalid JSON, so the endpoint gives 400 for them (D385, D477).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    Converters = [typeof(StrictEnumConverter<RecipientKind>), typeof(StrictEnumConverter<SubscriptionKind>), typeof(StrictEnumConverter<SubscriptionLevel>)])]
[JsonSerializable(typeof(SubscriptionRequest))]
[JsonSerializable(typeof(RoutingVerificationBody))]
public sealed partial class SubscriptionRequestJson : JsonSerializerContext;
