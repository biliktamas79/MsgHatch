using System.Text.Json.Serialization;

namespace MsgHatch.Templates.Api.Contracts;

/// <summary>
/// The JSON type information of the request bodies of the template endpoints, with camelCase names (section 4.22, D156). The
/// client writes with it, and the server reads with it. A request is strict (D549): an unknown member, a missing required
/// property, and a null value of a property that is not nullable are invalid JSON, so the endpoint gives 400 for them (D385,
/// D477).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(TemplateSaveRequest))]
[JsonSerializable(typeof(TemplateCheckRequest))]
[JsonSerializable(typeof(TemplatePreviewRequest))]
public sealed partial class TemplateRequestJson : JsonSerializerContext;
