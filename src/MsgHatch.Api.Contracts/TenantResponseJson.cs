using System.Text.Json.Serialization;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The JSON type information of the response bodies of the tenant endpoints, with camelCase names (section 4.26, D394). The
/// server writes with it, and the client reads with it. A response is tolerant (D549): the read ignores an unknown member. A
/// missing required property and a null value of a property that is not nullable are invalid JSON (D385).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(TenantEntryResponse))]
[JsonSerializable(typeof(TenantPageResponse))]
public sealed partial class TenantResponseJson : JsonSerializerContext;
