using System.Net;
using System.Text;
using System.Text.Json;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;

namespace MsgHatch;

/// <summary>
/// The HTTP calls of a client package with a body or a response of bytes, which the generator of D236 cannot write (D617). A
/// call maps each failure as the generated client does: the problem details of the server, a timeout, a failed connection, and
/// a body that does not read. The client packages compile this file.
/// </summary>
internal static class RawApiCalls
{
    /// <summary>Gives the relative URI of a route under the prefix, with each query value that is not null.</summary>
    public static Uri UriOf(string prefix, string path, params ReadOnlySpan<(string Name, string? Value)> query)
    {
        var uri = new StringBuilder(prefix.Trim('/')).Append(path);
        var separator = '?';
        foreach (var (name, value) in query)
        {
            if (value is not null)
            {
                uri.Append(separator).Append(name).Append('=').Append(Uri.EscapeDataString(value));
                separator = '&';
            }
        }

        return new Uri(uri.ToString().TrimStart('/'), UriKind.Relative);
    }

    /// <summary>
    /// Sends a request, and reads a response with a success status with <paramref name="read"/>. Each other status gives the
    /// error of its problem details. The response is disposed after the read.
    /// </summary>
    public static async Task<FailureOr<T>> SendAsync<T>(
        HttpClient client, HttpRequestMessage request, Func<HttpResponseMessage, CancellationToken, Task<FailureOr<T>>> read, CancellationToken ct)
    {
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? await read(response, ct).ConfigureAwait(false) : await ErrorOfAsync(response, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or HttpRequestException or IOException or JsonException)
        {
            return FailureOf(exception, ct);
        }
    }

    /// <summary>
    /// Sends a request, and gives a response with a success status to <paramref name="read"/>, which owns the response when it
    /// gives a value, for example through a stream of the body. A failure of the read and each other status dispose the
    /// response, and each other status gives the error of its problem details.
    /// </summary>
    public static async Task<FailureOr<T>> SendAndKeepAsync<T>(
        HttpClient client, HttpRequestMessage request, Func<HttpResponseMessage, CancellationToken, Task<FailureOr<T>>> read, CancellationToken ct)
    {
        HttpResponseMessage? response = null;
        try
        {
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            FailureOr<T> result = response.IsSuccessStatusCode ? await read(response, ct).ConfigureAwait(false) : await ErrorOfAsync(response, ct).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                response = null;
            }

            return result;
        }
        catch (Exception exception) when (exception is OperationCanceledException or HttpRequestException or IOException or JsonException)
        {
            return FailureOf(exception, ct);
        }
        finally
        {
            response?.Dispose();
        }
    }

    private static async Task<Failure> ErrorOfAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        string? detail = null;
        try
        {
            using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var problem = await JsonDocument.ParseAsync(body, default, ct).ConfigureAwait(false);
            if (problem.RootElement.ValueKind != JsonValueKind.Object)
            {
                return ErrorOfAStatus(status, detail);
            }

            detail = problem.RootElement.TryGetProperty("detail", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;
            var errorType = problem.RootElement.TryGetProperty("errorType", out var type)
                ? JsonSerializer.Deserialize(type, ApiErrorJson.Default.FailureTypeBody)
                : null;
            return errorType is null ? ErrorOfAStatus(status, detail) : ErrorProblems.ErrorOf(status, errorType, detail);
        }
        catch (JsonException)
        {
            return ErrorOfAStatus(status, detail);
        }
    }

    /// <summary>
    /// A 413 with no error type comes from the server before the route read the body: the body is larger than the limit of the
    /// route, for example <c>MaxFileBytes</c> of <c>TemplateFileOptions</c>, so it is an error of the input.
    /// </summary>
    private static Failure ErrorOfAStatus(int status, string? detail) =>
        status == (int)HttpStatusCode.RequestEntityTooLarge
            ? new Failure(FailureTypes.ValidationFailed, "The body of the request is larger than the limit of the route on the server, for example MaxFileBytes of TemplateFileOptions. The server gave 413.")
            : ErrorProblems.ErrorOf(status, null, detail);

    private static Failure FailureOf(Exception exception, CancellationToken ct) => exception switch
    {
        OperationCanceledException when ct.IsCancellationRequested => new Failure(FailureTypes.OperationCancelled),
        OperationCanceledException => new Failure(FailureTypes.Unavailable, "The HTTP request timed out. Raise the option Timeout of the API client, or check the server.", exception),
        HttpRequestException request => new Failure(FailureTypes.Unavailable, $"The HTTP request failed with the HttpRequestError {request.HttpRequestError}.", exception),
        IOException => new Failure(FailureTypes.Unavailable, "The connection ended during the read of the response body.", exception),
        _ => new Failure(FailureTypes.SerializationFailed, $"The response body must be valid JSON of the response type. {exception.Message}", exception),
    };
}
