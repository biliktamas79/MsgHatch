using System.Text.Json.Serialization;

namespace MsgHatch.Templates.Api.Contracts;

/// <summary>
/// The JSON type information of the response bodies of the template endpoints, with camelCase names and enum values as
/// strings (section 4.22, D156). The server writes with it, and the client reads with it. A response is tolerant (D549): the
/// read ignores an unknown member, and gives -1 for an unknown name of an enum. A missing required property, a null value of
/// a property that is not nullable, and an enum value as an integer are invalid JSON (D385).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    Converters = [typeof(TolerantEnumConverter<TemplatePartKind>)])]
[JsonSerializable(typeof(TemplateEntryResponse))]
[JsonSerializable(typeof(TemplateResponse))]
[JsonSerializable(typeof(IReadOnlyList<TemplateEntryResponse>))]
[JsonSerializable(typeof(IReadOnlyList<TemplateIssueResponse>))]
[JsonSerializable(typeof(IReadOnlyList<TemplatePartResponse>))]
[JsonSerializable(typeof(IReadOnlyList<TemplatePreviewResponse>))]
public sealed partial class TemplateResponseJson : JsonSerializerContext;
