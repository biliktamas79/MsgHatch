using System.Runtime.CompilerServices;
using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Traffic;

/// <summary>
/// The in-process traffic queries of a host with no <c>UseTrafficMonitoring</c> (D344): each call gives
/// <see cref="Errors.ValidationFailed"/>, so a page shows the error and does not fail.
/// </summary>
internal sealed class TrafficMonitoringOff : ITrafficQueries
{
    private static readonly Error _off = new(Errors.ValidationFailed, "The traffic monitoring of this host is off. Call UseTrafficMonitoring to turn it on (D344).");

    public static TrafficMonitoringOff Instance { get; } = new();

    public ValueTask<ErrorOr<IReadOnlyList<TrafficScope>>> GetScopesAsync(CancellationToken ct) =>
        ValueTask.FromResult(ErrorOr<IReadOnlyList<TrafficScope>>.ForError(_off));

    public async IAsyncEnumerable<ErrorOr<TrafficSecond>> WatchAsync(
        string? tenant, string? company, [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.CompletedTask;
        yield return _off;
    }
}
