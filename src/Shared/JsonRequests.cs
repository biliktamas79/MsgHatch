using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace MsgHatch;

/// <summary>
/// The check of the content type of a request with a JSON body (D385, D487). The <c>.AspNetCore</c> package of each
/// management API compiles this file.
/// </summary>
internal static class JsonRequests
{
    /// <summary>
    /// The endpoint filter of each route group of the management APIs (D487). A <c>POST</c> or a <c>PUT</c> with no readable
    /// JSON content type gives 415, also with no body, so a form of another site cannot post it with a cookie (D156). A
    /// <c>DELETE</c> gives 415 only when the request can have a body and has no readable JSON content type. A server with no
    /// <see cref="IHttpRequestBodyDetectionFeature"/> counts as a request that can have a body. Each other request goes to
    /// <paramref name="next"/>.
    /// </summary>
    /// <param name="context">The context of the route.</param>
    /// <param name="next">The next filter, or the route.</param>
    /// <returns>The 415 problem, or the result of <paramref name="next"/>.</returns>
    public static ValueTask<object?> RequireJsonContentTypeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.HttpContext.Request;
        return NeedsJsonContentType(request) && !HasReadableJsonContentType(request)
            ? ValueTask.FromResult<object?>(TypedResults.Problem(statusCode: StatusCodes.Status415UnsupportedMediaType))
            : next(context);
    }

    private static bool NeedsJsonContentType(HttpRequest request) =>
        HttpMethods.IsPost(request.Method)
        || HttpMethods.IsPut(request.Method)
        || (HttpMethods.IsDelete(request.Method) && CanHaveBody(request));

    private static bool CanHaveBody(HttpRequest request) =>
        request.HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody ?? true;

    /// <summary>
    /// Gives true for a JSON content type with no charset or with a charset that .NET knows. The read of a JSON body with
    /// another charset throws, so a route gives 415 before the read (H-10).
    /// </summary>
    private static bool HasReadableJsonContentType(HttpRequest request) =>
        request.HasJsonContentType()
        && MediaTypeHeaderValue.TryParse(request.ContentType, out var type)
        && (StringSegment.IsNullOrEmpty(type.Charset) || type.Encoding is not null);
}
