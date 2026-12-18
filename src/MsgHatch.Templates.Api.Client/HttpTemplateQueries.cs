using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Templates.Api.Contracts;
using MsgHatch.Templates.Management;

namespace MsgHatch.Templates.Api.Client;

/// <summary>
/// The template queries of one tenant key over HTTP (D227, D231). Each method runs <see cref="TemplateLookupRules"/> first,
/// so a request that breaks a rule gives its error with no HTTP call (D234). The API has no template id (D224), so the id of
/// the key of a read template is a stable id of its lookup, which a caller reads as opaque.
/// </summary>
/// <param name="api">The generated client of the routes.</param>
/// <param name="files">The client of the routes of the static files.</param>
/// <param name="key">The tenant key, whose tenant each request sends as <c>tenantId</c>.</param>
internal sealed class HttpTemplateQueries(TemplateApi api, TemplateFileApi files, TenantKey key) : ITemplateQueries
{
    private string? Tenant => key.Tenant?.Value;

    public async ValueTask<FailureOr<IReadOnlyList<TemplateEntry>>> GetTemplatesAsync(TemplateQuery query, CancellationToken ct) =>
        TemplateLookupRules.Check(query) is { } invalid
            ? invalid
            : ApiResults.All(await api.GetTemplatesAsync(query.Type?.Name, query.Scope, Tenant, ct).ConfigureAwait(false), static entry => entry.ToEntry());

    public async ValueTask<FailureOr<TemplateSource>> GetTemplateAsync(TemplateLookup lookup, CancellationToken ct) =>
        TemplateLookupRules.Check(lookup) is { } invalid
            ? invalid
            : ApiResults.One(
                await api.GetTemplateAsync(lookup.Type.Name, lookup.Language, lookup.Part, lookup.Kind, lookup.Scope, Tenant, ct).ConfigureAwait(false),
                static template => template.ToSource());

    public async ValueTask<FailureOr<TemplateFile>> GetTemplateFileAsync(TemplateLookup lookup, CancellationToken ct)
    {
        if (TemplateLookupRules.CheckFile(lookup) is { } invalid)
        {
            return invalid;
        }

        var file = await files.GetTemplateFileAsync(lookup.Language, lookup.Part, lookup.Scope, Tenant, ct).ConfigureAwait(false);
        return file.IsFailure ? file.Failure : new TemplateFile(new TemplateKey(StableIdOf(lookup), file.Value.Version), file.Value.Content);
    }

    public async ValueTask<FailureOr<IReadOnlyList<TemplatePartInfo>>> GetTemplatePartsAsync(MessageType? type, CancellationToken ct) =>
        ApiResults.All(await api.GetTemplatePartsAsync(type?.Name, Tenant, ct).ConfigureAwait(false), static part => part.ToPartInfo());

    public async ValueTask<FailureOr<IReadOnlyList<TemplateIssue>>> CheckTemplateAsync(TemplateLookup lookup, string text, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(text);
        return (TemplateLookupRules.Check(lookup) ?? TemplateLookupRules.CheckText(text)) is { } invalid
            ? invalid
            : ApiResults.All(
                await api.CheckTemplateAsync(
                    lookup.Type.Name, lookup.Language, lookup.Part, lookup.Kind, new TemplateCheckRequest(text), lookup.Scope, Tenant, ct).ConfigureAwait(false),
                static issue => issue.ToIssue());
    }

    public async ValueTask<FailureOr<IReadOnlyList<TemplatePreview>>> PreviewTemplateAsync(TemplateLookup lookup, string text, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(text);
        return (TemplateLookupRules.Check(lookup) ?? TemplateLookupRules.CheckText(text)) is { } invalid
            ? invalid
            : ApiResults.All(
                await api.PreviewTemplateAsync(
                    lookup.Type.Name, lookup.Language, lookup.Part, lookup.Kind, new TemplatePreviewRequest(text), lookup.Scope, Tenant, ct).ConfigureAwait(false),
                static preview => preview.ToPreview());
    }

    private static string StableIdOf(TemplateLookup lookup) =>
        $"{lookup.Type.Name}/{lookup.Language}/{lookup.Part}/{lookup.Kind}" + (lookup.Scope is { } scope ? $"?companyId={Uri.EscapeDataString(scope)}" : string.Empty);
}
