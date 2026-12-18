using System.Globalization;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Management;

namespace MsgHatch.Api.Client;

/// <summary>
/// The route of the download of one attachment of an outgoing message (D617), with a response of bytes, which the generator
/// cannot write. The route takes the optional query value <c>tenantId</c>. The content of the attachment is a stream of the
/// response body that owns the response, so the caller reads the bytes while they come, and disposes the response with the stream.
/// </summary>
/// <param name="client">The HTTP client of the API.</param>
/// <param name="prefix">The prefix of the routes.</param>
internal sealed class DeliveryAttachmentApi(HttpClient client, string prefix)
{
    public async Task<FailureOr<OutgoingAttachment>> GetOutgoingAttachmentAsync(Guid id, int position, string? tenantId, CancellationToken ct)
    {
        var path = DeliveryApiRoutes.OutgoingAttachment
            .Replace("{id:guid}", id.ToString("D"), StringComparison.Ordinal)
            .Replace("{position:int}", position.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        using var request = new HttpRequestMessage(HttpMethod.Get, RawApiCalls.UriOf(prefix, path, (DeliveryApiRoutes.Query.TenantId, tenantId)));
        return await RawApiCalls.SendAndKeepAsync<OutgoingAttachment>(client, request, static async (response, ct) =>
        {
            var fileName = response.Content.Headers.ContentDisposition is { } disposition ? disposition.FileNameStar ?? disposition.FileName?.Trim('"') : null;
            var contentType = response.Content.Headers.ContentType?.ToString();
            return fileName is { Length: > 0 } && contentType is { Length: > 0 }
                ? FailureOr<OutgoingAttachment>.ForValue(new OutgoingAttachment(fileName, contentType, new ResponseStream(response, await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))))
                : new Failure(FailureTypes.SerializationFailed, "The response of an attachment must have a file name in its Content-Disposition and a Content-Type. It has none.");
        }, ct).ConfigureAwait(false);
    }
}
