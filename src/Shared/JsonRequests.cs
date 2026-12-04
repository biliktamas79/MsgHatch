using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace MsgHatch;

/// <summary>
/// The check of the content type of a request with a JSON body (D385). The <c>.AspNetCore</c> package of each management
/// API compiles this file.
/// </summary>
internal static class JsonRequests
{
    /// <summary>
    /// Gives true for a JSON content type with no charset or with a charset that .NET knows. The read of a JSON body with
    /// another charset throws, so a route gives 415 before the read (H-10).
    /// </summary>
    public static bool HasReadableJsonContentType(this HttpRequest request) =>
        request.HasJsonContentType()
        && MediaTypeHeaderValue.TryParse(request.ContentType, out var type)
        && (StringSegment.IsNullOrEmpty(type.Charset) || type.Encoding is not null);
}
