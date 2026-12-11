using System.Runtime.CompilerServices;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The in-process traffic queries of a host with no <c>UseTrafficMonitoring</c> (D344): each call gives
/// <see cref="FailureTypes.ValidationFailed"/>, so a page shows the error and does not fail.
/// </summary>
internal sealed class TrafficMonitoringOff : ITrafficQueries
{
    private static readonly Failure _off = new(FailureTypes.ValidationFailed, "The traffic monitoring of this host is off. Call UseTrafficMonitoring to turn it on (D344).");

    public static TrafficMonitoringOff Instance { get; } = new();

    public ValueTask<FailureOr<IReadOnlyList<TrafficScope>>> GetScopesAsync(CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<TrafficScope>>.ForFailure(_off));

    public async IAsyncEnumerable<FailureOr<TrafficSecond>> WatchAsync(
        string? tenant, string? company, [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.CompletedTask;
        yield return _off;
    }
}
