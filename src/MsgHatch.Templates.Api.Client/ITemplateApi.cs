using MsgHatch.Domain.Failures;
using MsgHatch.Http;
using MsgHatch.Templates.Api.Contracts;

namespace MsgHatch.Templates.Api.Client;

/// <summary>
/// The routes of the template management API (D224, D240, D241, D256). The generator writes <c>TemplateApi</c>, which sends each
/// call and gives each failure as a <see cref="Failure"/> (D233, D236). Each route takes the optional query value <c>tenantId</c>.
/// </summary>
[HttpApi(typeof(TemplateRequestJson), typeof(TemplateResponseJson))]
internal interface ITemplateApi
{
    [HttpCall("GET", TemplateApiRoutes.Templates)]
    Task<FailureOr<IReadOnlyList<TemplateEntryResponse>>> GetTemplatesAsync(string? messageType, string? companyId, string? tenantId, CancellationToken ct);

    [HttpCall("GET", TemplateApiRoutes.Parts)]
    Task<FailureOr<IReadOnlyList<TemplatePartResponse>>> GetTemplatePartsAsync(string? messageType, string? tenantId, CancellationToken ct);

    [HttpCall("GET", TemplateApiRoutes.Template)]
    Task<FailureOr<TemplateResponse>> GetTemplateAsync(
        string messageType, string language, string part, TemplatePartKind kind, string? companyId, string? tenantId, CancellationToken ct);

    [HttpCall("POST", TemplateApiRoutes.Check)]
    Task<FailureOr<IReadOnlyList<TemplateIssueResponse>>> CheckTemplateAsync(
        string messageType, string language, string part, TemplatePartKind kind, [HttpBody] TemplateCheckRequest body, string? companyId,
        string? tenantId, CancellationToken ct);

    [HttpCall("POST", TemplateApiRoutes.Preview)]
    Task<FailureOr<IReadOnlyList<TemplatePreviewResponse>>> PreviewTemplateAsync(
        string messageType, string language, string part, TemplatePartKind kind, [HttpBody] TemplatePreviewRequest body, string? companyId,
        string? tenantId, CancellationToken ct);

    [HttpCall("PUT", TemplateApiRoutes.Template)]
    Task<FailureOr<TemplateEntryResponse>> SaveTemplateAsync(
        string messageType, string language, string part, TemplatePartKind kind, [HttpBody] TemplateSaveRequest body, string? companyId,
        string? tenantId, CancellationToken ct);

    [HttpCall("DELETE", TemplateApiRoutes.Template)]
    Task<Failure?> DeleteTemplateAsync(
        string messageType, string language, string part, TemplatePartKind kind, string? companyId, string? tenantId, CancellationToken ct);
}
