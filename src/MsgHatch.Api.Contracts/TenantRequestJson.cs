using System.Text.Json.Serialization;

namespace MsgHatch.Api.Contracts;

/// <summary>
/// The JSON type information of the request bodies of the tenant endpoints, with camelCase names (section 4.26, D394). The
/// client writes with it, and the server reads with it. A request is strict (D549): an unknown member, a missing required
/// property, and a null value of a property that is not nullable are invalid JSON, so the endpoint gives 400 for them (D385,
/// D477).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(TenantEntryRequest))]
public sealed partial class TenantRequestJson : JsonSerializerContext;
