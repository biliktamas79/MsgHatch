using System.Text.Json;
using System.Text.Json.Serialization;
using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Routing;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The JSON type information of the response bodies of the delivery endpoints, with camelCase names and enum values as
/// strings (section 4.19, D291). The server writes with it, and the client reads with it. A response is tolerant (D549): the
/// read ignores an unknown member, gives -1 for an unknown name of an enum, and leaves an unknown name of a flags value out.
/// A missing required property, a null value of a property that is not nullable, and an enum value as an integer are
/// invalid JSON (D385). The client reads the body of a content route as a <see cref="JsonElement"/>, and gives its text
/// (D290, D294).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    Converters = [
        typeof(TolerantEnumConverter<ChannelDownReason>), typeof(TolerantEnumConverter<ChannelFeatures>), typeof(TolerantEnumConverter<DeliveryStatus>),
        typeof(TolerantEnumConverter<DeliveryTargetKind>), typeof(TolerantEnumConverter<MessageFlags>), typeof(TolerantEnumConverter<PublishOutcome>)])]
[JsonSerializable(typeof(IReadOnlyList<ChannelStatusResponse>))]
[JsonSerializable(typeof(TrafficReportResponse))]
[JsonSerializable(typeof(MessagePageResponse<ReceivedMessageSummaryResponse>))]
[JsonSerializable(typeof(MessagePageResponse<OutgoingMessageSummaryResponse>))]
[JsonSerializable(typeof(OutgoingMessageDetailResponse))]
[JsonSerializable(typeof(DeliveryActionResponse))]
[JsonSerializable(typeof(DeletedMessagesResponse))]
[JsonSerializable(typeof(JsonElement))]
public sealed partial class DeliveryResponseJson : JsonSerializerContext;
