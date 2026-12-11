namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The monitor of the live traffic of the process (D343). <c>UseTrafficMonitoring</c> registers it, and the host runs it in
/// its worker next to the dispatch loops, because the core registers no hosted service (D101).
/// </summary>
public interface ITrafficMonitor
{
    /// <summary>
    /// Closes each second two seconds after its start, keeps the closed seconds of each tenant, and gives them to the
    /// watches of <see cref="ITrafficQueries"/>, until the token is cancelled. Then it returns, and does not throw
    /// <see cref="OperationCanceledException"/>. Run it one time in a process.
    /// </summary>
    /// <param name="ct">The token that stops the monitor.</param>
    /// <returns>A task that completes when the monitor stopped.</returns>
    ValueTask RunAsync(CancellationToken ct);
}
