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
    /// <returns>Null, or <see cref="FailureTypes.ValidationFailed"/>.</returns>
    /// <exception cref="ArgumentNullException">The request is null.</exception>
    public static Failure? Check(RoutingVerificationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.TestUsers is null ? Invalid("A verification must have a list of test users. TestUsers is null.")
            : request.Languages is null ? Invalid("A verification must have a list of languages. Languages is null.")
            : PositionOfFirst(request.Languages, string.IsNullOrWhiteSpace) is var emptyLanguage and > 0
                ? Invalid($"Each language of a verification must have a name. Language {emptyLanguage} of {request.Languages.Count} is null, empty, or white space.")
            : request.TestUsers.Count > _maxTestUsers
                ? Invalid($"A verification must have at most {_maxTestUsers} test users. It has {request.TestUsers.Count}.")
            : request.Languages.Count > _maxLanguages
                ? Invalid($"A verification must have at most {_maxLanguages} languages. It has {request.Languages.Count}.")
            : PositionOfFirst(request.TestUsers, static user => user.Value is null) is var defaultUser and > 0
                ? Invalid($"Each test user must not be the default of its id type, because the default has no name (D385). Test user {defaultUser} of {request.TestUsers.Count} is the default.")
            : request.Type is { Name: null }
                ? Invalid("The message type of a verification must not be the default of its id type, because the default has no name (D385).")
            : null;
    }

    private static int PositionOfFirst<T>(IReadOnlyList<T> items, Func<T, bool> breaksTheRule) =>
        items.Index().Where(item => breaksTheRule(item.Item)).Select(static item => item.Index + 1).FirstOrDefault();

    private static Failure Invalid(string message) => new(FailureTypes.ValidationFailed, message);
}
