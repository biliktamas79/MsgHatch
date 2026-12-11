using System.Text.Json.Serialization;
using MsgHatch.Domain.Routing;
using MsgHatch.Subscriptions.Verification;

namespace MsgHatch.Subscriptions.Api.Contracts;

/// <summary>
/// The JSON type information of the response bodies of the subscription endpoints, with camelCase names and enum values as
/// strings (section 4.17). The server writes with it, and the client reads with it. A response is tolerant (D549): the read
/// ignores an unknown member, gives -1 for an unknown name of an enum, and leaves an unknown name of a flags value out. A
/// missing required property, a null value of a property that is not nullable, and an enum value as an integer are invalid
/// JSON (D385).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    Converters = [
        typeof(TolerantEnumConverter<ChannelFeatures>), typeof(TolerantEnumConverter<DeliveryTargetKind>), typeof(TolerantEnumConverter<RecipientKind>),
        typeof(TolerantEnumConverter<RoutingCheckOutcome>), typeof(TolerantEnumConverter<SubscriptionKind>), typeof(TolerantEnumConverter<SubscriptionLevel>)])]
[JsonSerializable(typeof(SubscriptionResponse))]
[JsonSerializable(typeof(SubscriptionPageResponse))]
[JsonSerializable(typeof(IReadOnlyList<SubscriptionCountResponse>))]
[JsonSerializable(typeof(IReadOnlyList<MessageTypeResponse>))]
[JsonSerializable(typeof(IReadOnlyList<ChannelResponse>))]
[JsonSerializable(typeof(RoutingVerificationResponse))]
public sealed partial class SubscriptionResponseJson : JsonSerializerContext;
