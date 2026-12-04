using System.Text.Json.Serialization;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The JSON type information of the request and response bodies of the tenant endpoints, with camelCase names (section 4.26,
/// D394). A missing required property and a null value of a property that is not nullable are invalid JSON, so the endpoint
/// gives 400 for them (D385).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(TenantEntryRequest))]
[JsonSerializable(typeof(TenantEntryResponse))]
[JsonSerializable(typeof(TenantPageResponse))]
public sealed partial class TenantEndpointJson : JsonSerializerContext;
