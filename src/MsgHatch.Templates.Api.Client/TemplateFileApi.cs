using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MsgHatch.Domain.Failures;
using MsgHatch.Templates.Api.Contracts;

namespace MsgHatch.Templates.Api.Client;

/// <summary>
/// The routes of the static files of the template management API (D617), with a body or a response of bytes, which the
/// generator cannot write. Each route takes the optional query values <c>companyId</c> and <c>tenantId</c>.
/// </summary>
/// <param name="client">The HTTP client of the API.</param>
/// <param name="prefix">The prefix of the routes.</param>
internal sealed class TemplateFileApi(HttpClient client, string prefix)
{
    private const string _octetStream = "application/octet-stream";

    public Task<FailureOr<(byte[] Content, long Version)>> GetTemplateFileAsync(string language, string name, string? companyId, string? tenantId, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, UriOf(language, name, companyId, tenantId, version: null));
        return SendAsync<(byte[] Content, long Version)>(request, static async (response, ct) =>
        {
            var version = VersionOf(response.Headers.ETag);
            return version is null
                ? new Failure(FailureTypes.SerializationFailed, "The response of a static file must have the version of the file as its ETag, for example \"638000000000000000\". It has none.")
                : FailureOr<(byte[] Content, long Version)>.ForValue((await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false), version.Value));
        }, ct);
    }

    public Task<FailureOr<TemplateEntryResponse>> SaveTemplateFileAsync(
        string language, string name, ReadOnlyMemory<byte> content, long version, string? companyId, string? tenantId, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, UriOf(language, name, companyId, tenantId, version))
        {
            Content = new ReadOnlyMemoryContent(content) { Headers = { ContentType = new MediaTypeHeaderValue(_octetStream) } },
        };
        return SendAsync<TemplateEntryResponse>(request, static async (response, ct) =>
            await response.Content.ReadFromJsonAsync(TemplateResponseJson.Default.TemplateEntryResponse, ct).ConfigureAwait(false) is { } entry
                ? FailureOr<TemplateEntryResponse>.ForValue(entry)
                : new Failure(FailureTypes.SerializationFailed, "The response body must be a JSON value of TemplateEntryResponse. It is the JSON null."), ct);
    }

    public async Task<Failure?> DeleteTemplateFileAsync(string language, string name, string? companyId, string? tenantId, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, UriOf(language, name, companyId, tenantId, version: null));
        var deleted = await SendAsync(request, static (_, _) => Task.FromResult(FailureOr<bool>.ForValue(true)), ct).ConfigureAwait(false);
        return deleted.Failure;
    }

    private static long? VersionOf(EntityTagHeaderValue? entityTag) =>
        entityTag is { IsWeak: false, Tag: { Length: > 2 } tag } && long.TryParse(tag.AsSpan(1, tag.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            ? version
            : null;

    private async Task<FailureOr<T>> SendAsync<T>(HttpRequestMessage request, Func<HttpResponseMessage, CancellationToken, Task<FailureOr<T>>> read, CancellationToken ct)
    {
        using (request)
        {
            return await RawApiCalls.SendAsync(client, request, read, ct).ConfigureAwait(false);
        }
    }

    private Uri UriOf(string language, string name, string? companyId, string? tenantId, long? version) =>
        RawApiCalls.UriOf(
            prefix,
            TemplateApiRoutes.File.Replace("{language}", Uri.EscapeDataString(language), StringComparison.Ordinal)
                .Replace("{name}", Uri.EscapeDataString(name), StringComparison.Ordinal),
            ("companyId", companyId),
            ("tenantId", tenantId),
            (TemplateApiRoutes.Version, version?.ToString(CultureInfo.InvariantCulture)));
}
