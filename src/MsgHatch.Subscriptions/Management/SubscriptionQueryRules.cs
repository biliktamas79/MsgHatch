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

    /// <summary>Checks the page of a query: the limit is 1 to 500.</summary>
    /// <param name="query">The query.</param>
    /// <returns>Null, or <see cref="Errors.ValidationFailed"/>.</returns>
    /// <exception cref="ArgumentNullException">The query is null.</exception>
    public static Error? Check(SubscriptionQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.Limit is < 1 or > _maxLimit ? new Error(Errors.ValidationFailed, $"The limit is not 1 to {_maxLimit}.") : null;
    }
}
