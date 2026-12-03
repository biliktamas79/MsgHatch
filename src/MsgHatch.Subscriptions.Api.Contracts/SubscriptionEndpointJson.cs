using System.Text.Json.Serialization;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.Verification;

namespace MsgHatch.Subscriptions.Api.Contracts;

/// <summary>
/// The JSON type information of the request and response bodies of the subscription endpoints, with camelCase names and
/// enum values as strings (section 4.17). A missing required property, a null value of a property that is not nullable,
/// and an enum value as an integer are invalid JSON, so the endpoint gives 400 for them (D385).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    Converters = [
        typeof(StrictEnumConverter<ChannelFeatures>), typeof(StrictEnumConverter<DeliveryTargetKind>), typeof(StrictEnumConverter<RecipientKind>),
        typeof(StrictEnumConverter<RoutingCheckOutcome>), typeof(StrictEnumConverter<SubscriptionKind>), typeof(StrictEnumConverter<SubscriptionLevel>)])]
[JsonSerializable(typeof(SubscriptionRequest))]
[JsonSerializable(typeof(SubscriptionResponse))]
[JsonSerializable(typeof(SubscriptionPageResponse))]
[JsonSerializable(typeof(IReadOnlyList<SubscriptionCountResponse>))]
[JsonSerializable(typeof(IReadOnlyList<MessageTypeResponse>))]
[JsonSerializable(typeof(IReadOnlyList<ChannelResponse>))]
[JsonSerializable(typeof(RoutingVerificationBody))]
[JsonSerializable(typeof(RoutingVerificationResponse))]
public sealed partial class SubscriptionEndpointJson : JsonSerializerContext;
