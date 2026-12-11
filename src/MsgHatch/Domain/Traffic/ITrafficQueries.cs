using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The queries of the live traffic (D344). It is a tenant service, but the monitor belongs to the process, so the
/// queries of each key watch each tenant, as the channels of the delivery queries belong to all tenants (D106, D289). A
/// member gives a <see cref="Failure"/> for a failure, and does not throw.
/// </summary>
public interface ITrafficQueries
{
    /// <summary>
    /// Gives the tenants that the monitor saw or that a caller watched, each with its companies, and the traffic with no
    /// tenant last.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The scopes, or the error.</returns>
    ValueTask<FailureOr<IReadOnlyList<TrafficScope>>> GetScopesAsync(CancellationToken ct);

    /// <summary>
    /// Gives the kept seconds of a scope, oldest first, and then each closed second, until the token is cancelled. A
    /// cancel ends the stream with no exception. The second of a tenant has the received rows and all outgoing rows, and
    /// the second of a company has only the outgoing rows of that company. An error that is not transient, for example
    /// <see cref="FailureTypes.ValidationFailed"/> for an id that is not valid, is the last item. A transient error, for example
    /// <see cref="FailureTypes.Unavailable"/> while a client connects again, does not end the stream.
    /// </summary>
    /// <param name="tenant">The tenant, or null for the traffic with no tenant.</param>
    /// <param name="company">The company, or null for the whole tenant.</param>
    /// <param name="ct">The token that ends the watch.</param>
    /// <returns>The seconds and the errors of the watch.</returns>
    IAsyncEnumerable<FailureOr<TrafficSecond>> WatchAsync(string? tenant, string? company, CancellationToken ct);
}
