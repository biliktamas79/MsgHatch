using System.Text.Json;
using System.Text.Json.Serialization;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Management;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The JSON type information of the request and response bodies of the delivery endpoints, with camelCase names and
/// enum values as strings (section 4.19, D291). A missing required property, a null value of a property that is not
/// nullable, and an enum value as an integer are invalid JSON, so the endpoint gives 400 for them (D385). The client reads the body of a content route as a <see cref="JsonElement"/>, and gives its text (D290, D294).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    Converters = [
        typeof(StrictEnumConverter<ChannelDownReason>), typeof(StrictEnumConverter<ChannelFeatures>), typeof(StrictEnumConverter<DeliveryStatus>),
        typeof(StrictEnumConverter<DeliveryTargetKind>), typeof(StrictEnumConverter<MessageFlags>), typeof(StrictEnumConverter<PublishOutcome>)])]
[JsonSerializable(typeof(PauseRequest))]
[JsonSerializable(typeof(PurgeRequest))]
[JsonSerializable(typeof(InboxFilterRequest))]
[JsonSerializable(typeof(OutboxFilterRequest))]
[JsonSerializable(typeof(IReadOnlyList<ChannelStatusResponse>))]
[JsonSerializable(typeof(TrafficReportResponse))]
[JsonSerializable(typeof(MessagePageResponse<ReceivedMessageSummaryResponse>))]
[JsonSerializable(typeof(MessagePageResponse<OutgoingMessageSummaryResponse>))]
[JsonSerializable(typeof(OutgoingMessageDetailResponse))]
[JsonSerializable(typeof(DeliveryActionResult))]
[JsonSerializable(typeof(DeletedMessages))]
[JsonSerializable(typeof(JsonElement))]
public sealed partial class DeliveryEndpointJson : JsonSerializerContext;
