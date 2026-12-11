using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The health role of a dispatch store (D551), for the inbox and the outbox: the check of the store for the store
/// check of the health checks (D441). Each store of the inbox and each store of the outbox implements it. The setup
/// registers no service of this role, because both sides share it. A store returns a <see cref="Failure"/> for a
/// failure, and does not throw.
/// </summary>
public interface IStoreHealthCheck
{
    /// <summary>
    /// Checks that the store answers, for the store check of the health checks (D441). The store decides how it checks
    /// itself, and the check changes no message: a file store creates, reads, and deletes a probe file, and a database store
    /// opens its connection and reads its table with a query that gives no row.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Null when the store answers, else the error.</returns>
    ValueTask<Failure?> CheckHealthAsync(CancellationToken ct);
}
