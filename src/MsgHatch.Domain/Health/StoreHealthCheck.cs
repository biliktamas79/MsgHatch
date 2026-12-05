using Microsoft.Extensions.Diagnostics.HealthChecks;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Persistence;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Health;

/// <summary>
/// The inbox store check or the outbox store check (D430, D431, D434). A successful claim of a dispatch loop of the store
/// that is newer than <c>TrafficWindow</c>, with no failed last claim, gives <c>Healthy</c> with no store call. Else one
/// shared refresh calls the health check of the store in each storage (D441), and the check keeps its result for
/// <c>CacheDuration</c>. The refresh uses no token of a run, so the cancel of a run stops only its own wait. The result
/// holds only names, counts, and ages (D433).
/// </summary>
/// <param name="store">The topic of the loops of the store, <c>inbox</c> or <c>outbox</c>, which also names the store in a description.</param>
/// <param name="loops">The dispatch loops of the process.</param>
/// <param name="checkStorages">The health check of the store in each storage.</param>
/// <param name="options">The options of the check.</param>
/// <param name="time">The clock.</param>
internal sealed class StoreHealthCheck(
    string store,
    DispatchLoops loops,
    Func<CancellationToken, ValueTask<StorageCheck>> checkStorages,
    StoreCheckOptions options,
    TimeProvider time) : IHealthCheck
{
    private readonly Lock _lock = new();
    private Task<ErrorOr<StorageCheck>>? _refresh;
    private ErrorOr<StorageCheck>? _kept;
    private long _keptAt;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var (claimError, answeredAtUtc) = LastClaims();
        if (claimError is null && answeredAtUtc is { } atUtc)
        {
            return HealthCheckResult.Healthy($"The {store} store answered a claim {WholeSeconds(time.GetUtcNowDateTime() - atUtc)} seconds ago.");
        }

        var storages = await StoragesAsync().WaitAsync(cancellationToken);
        return ResultOf(storages, claimError, context.Registration.FailureStatus);
    }

    private static long WholeSeconds(TimeSpan age) => (long)age.TotalSeconds;

    /// <summary>The first error of the last claims of the loops of the store, at each age, and the newest successful claim within <c>TrafficWindow</c>.</summary>
    private (ErrorType? ClaimError, DateTime? AnsweredAtUtc) LastClaims()
    {
        var nowUtc = time.GetUtcNowDateTime();
        ErrorType? claimError = null;
        DateTime? answeredAtUtc = null;
        foreach (var loop in loops.All)
        {
            if (!loop.Topic.Name.StartsWith(store, StringComparison.Ordinal))
            {
                continue;
            }

            var claim = loop.LastClaim;
            claimError ??= claim.Error;
            if (claim is { Error: null, AtUtc: { } atUtc } && nowUtc - atUtc < options.TrafficWindow && (answeredAtUtc is null || atUtc > answeredAtUtc))
            {
                answeredAtUtc = atUtc;
            }
        }

        return (claimError, answeredAtUtc);
    }

    private Task<ErrorOr<StorageCheck>> StoragesAsync()
    {
        lock (_lock)
        {
            if (_kept is { } kept && time.GetElapsedTime(_keptAt) < options.CacheDuration)
            {
                return Task.FromResult(kept);
            }

            return _refresh ??= Task.Run(RefreshAsync);
        }
    }

    private async Task<ErrorOr<StorageCheck>> RefreshAsync()
    {
        var storages = await Boundary.RunAsync(
            static async check => (ErrorOr<StorageCheck>)await check(CancellationToken.None), checkStorages, CancellationToken.None);
        lock (_lock)
        {
            _kept = storages;
            _keptAt = time.GetTimestamp();
            _refresh = null;
        }

        return storages;
    }

    private HealthCheckResult ResultOf(ErrorOr<StorageCheck> storages, ErrorType? claimError, HealthStatus failureStatus)
    {
        if (storages.IsError)
        {
            return new HealthCheckResult(
                failureStatus, $"The {store} store failed with {storages.Error.Type.Name}.", data: new Dictionary<string, object> { ["error"] = storages.Error.Type.Name });
        }

        var check = storages.Value;
        if (check.FirstError is { } error)
        {
            var data = new Dictionary<string, object> { ["storages"] = check.Storages, ["failedStorages"] = check.Failed, ["error"] = error.Type.Name };
            return check.SystemFailed
                ? new HealthCheckResult(failureStatus, $"The {store} store failed with {error.Type.Name}.", data: data)
                : HealthCheckResult.Degraded(
                    $"The {store} store of {check.Failed} of {check.Storages} storages failed with {error.Type.Name}. The log has the tenant ids.", data: data);
        }

        if (claimError is not null)
        {
            return HealthCheckResult.Degraded(
                $"The last claim of the {store} failed with {claimError.Name}, and the health check of the store passes.",
                data: new Dictionary<string, object> { ["claimError"] = claimError.Name });
        }

        return HealthCheckResult.Healthy(
            check.Storages == 1 ? $"The {store} store answers in 1 storage." : $"The {store} store answers in {check.Storages} storages.",
            new Dictionary<string, object> { ["storages"] = check.Storages });
    }
}
