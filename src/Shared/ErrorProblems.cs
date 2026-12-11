using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using MsgHatch.Api.Contracts;
using MsgHatch.Domain.Failures;

namespace MsgHatch;

/// <summary>
/// The problem details of each error (D233, D367). The <c>.AspNetCore</c> package of each management API compiles this file,
/// and the client packages compile <c>ErrorProblems.Responses.cs</c>, so each package has only the half that it calls. So no
/// public type has an HTTP status, and the domain gets no ASP.NET Core reference.
/// </summary>
internal static partial class ErrorProblems
{
    private const string _serverErrorDetail = "The request failed on the server. The log of the server has the cause.";

    /// <summary>
    /// Gives the status of a type: 400, 403, 404, 409, 410, 422, 429, 499, or 503, and 500 for each other type. The credential
    /// errors of a channel give 503, because a 401 tells a client that the server refused its own token (D440). A cancelled
    /// operation gives 499, the status of a request that the client closed, because it is not an error of the server (D483).
    /// </summary>
    public static int StatusCodeOf(FailureType type) =>
        type == FailureTypes.ValidationFailed ? 400
        : type == FailureTypes.Rejected ? 403
        : type == FailureTypes.NotFound ? 404
        : type == FailureTypes.Conflict ? 409
        : type == FailureTypes.Expired ? 410
        : type == FailureTypes.TemplateInvalid ? 422
        : type == FailureTypes.RateLimited ? 429
        : type == FailureTypes.OperationCancelled ? 499
        : type == FailureTypes.Unavailable || type == FailureTypes.Unauthenticated || type == FailureTypes.CredentialsUnavailable ? 503
        : 500;

    /// <summary>
    /// Writes an error as problem details: the status of <see cref="StatusCodeOf"/>, the error name as the title, and the
    /// member <c>errorType</c>. A server error gives one fixed detail, and each other error gives its message (D367).
    /// </summary>
    public static ProblemHttpResult Problem(Failure error) =>
        TypedResults.Problem(
            detail: IsServerError(error) ? _serverErrorDetail : error.Message,
            statusCode: StatusCodeOf(error.Type),
            title: error.Type.Name,
            extensions: new Dictionary<string, object?> { ["errorType"] = ErrorTypeJsonOf(error.Type) });

    /// <summary>
    /// An error with an exception, or with a status of 500 or more (D488). Its message can have the text of an exception or of
    /// a provider, for example a file path or a text of a database server, so it gets the fixed detail. A new error type with
    /// a status of 500 or more gets the fixed detail with no change of this rule.
    /// </summary>
    private static bool IsServerError(Failure error) => error.Exception is not null || StatusCodeOf(error.Type) >= 500;

    private static JsonElement ErrorTypeJsonOf(FailureType type) =>
        JsonSerializer.SerializeToElement(FailureTypeBody.From(type), ApiErrorJson.Default.FailureTypeBody);
}
