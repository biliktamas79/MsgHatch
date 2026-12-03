using MsgHatch.Domain.Failures;

namespace MsgHatch.Subscriptions.Verification;

/// <summary>
/// The rules of a routing verification request that need no state (D234, D248). Each implementation of
/// <see cref="IRoutingVerifier"/> runs them first, so each implementation gives the same first error for a request, and
/// the HTTP client gives it with no HTTP call.
/// </summary>
public static class RoutingVerificationRules
{
    private const int _maxTestUsers = 100;
    private const int _maxLanguages = 20;

    /// <summary>
    /// Checks a request: the test users and the languages are lists, no language is null, empty, or white space, and the
    /// request has at most 100 test users and 20 languages (D377). No test user and no message type is the default of its id
    /// type (D385).
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>Null, or <see cref="Errors.ValidationFailed"/>.</returns>
    /// <exception cref="ArgumentNullException">The request is null.</exception>
    public static Error? Check(RoutingVerificationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.TestUsers is null || request.Languages is null || request.Languages.Any(string.IsNullOrWhiteSpace)
            ? new Error(Errors.ValidationFailed, "A verification needs the test users and the languages, and no language is empty.")
            : request.TestUsers.Count > _maxTestUsers || request.Languages.Count > _maxLanguages
                ? new Error(Errors.ValidationFailed, $"A verification has at most {_maxTestUsers} test users and {_maxLanguages} languages.")
                : request.TestUsers.Any(static user => user.Value is null) || request.Type is { Name: null }
                    ? new Error(Errors.ValidationFailed, "A test user and the message type are not the default of their id type.")
                    : null;
    }
}
