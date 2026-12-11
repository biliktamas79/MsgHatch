using MsgHatch.Domain.Failures;

namespace MsgHatch.Subscriptions.Management;

/// <summary>
/// The rules of a subscription query that need no state (D234, D377). Each implementation of
/// <see cref="ISubscriptionQueries"/> runs them first, so each implementation gives the same first error for a query, and
/// the HTTP client gives it with no HTTP call.
/// </summary>
public static class SubscriptionQueryRules
{
    private const int _maxLimit = 500;

    /// <summary>Checks a query: the limit is 1 to 500, and no filter is the default of its id type (D385).</summary>
    /// <param name="query">The query.</param>
    /// <returns>Null, or <see cref="FailureTypes.ValidationFailed"/>.</returns>
    /// <exception cref="ArgumentNullException">The query is null.</exception>
    public static Failure? Check(SubscriptionQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.Limit is < 1 or > _maxLimit
                ? new Failure(FailureTypes.ValidationFailed, $"The limit must be 1 to {_maxLimit}. It is {query.Limit}.")
            : query is { Type.Name: null } or { Company.Value: null } or { User.Value: null }
                ? new Failure(FailureTypes.ValidationFailed, $"The filter {DefaultFilterOf(query)} must not be the default of its id type, because the default has no name (D385).")
            : null;
    }

    private static string DefaultFilterOf(SubscriptionQuery query) =>
        query is { Type.Name: null } ? nameof(query.Type) : query is { Company.Value: null } ? nameof(query.Company) : nameof(query.User);
}
