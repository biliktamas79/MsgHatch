using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Health;

/// <summary>
/// The result cache of a check that reads a store (D434). A run within <c>CacheDuration</c> of the last refresh gives the
/// kept result. A later run starts one refresh, and the runs during that refresh share it. With
/// <c>waitForEachRefresh</c>, each such run waits for the refresh, as a store check does, so a store that does not answer
/// shows at the timeout of the check. Else only a run with no kept result waits, and the other runs give the kept result
/// with no wait, as the backlog check and a channel check do. A refresh with an error keeps the last value with the error.
/// A refresh runs inside <see cref="Boundary"/>, and uses no token of a run.
/// </summary>
// ponytail: a cache in each check, one shared snapshot of the stores if many checks load them
internal sealed class KeptRefresh<T>(Func<CancellationToken, ValueTask<FailureOr<T>>> load, TimeSpan cacheDuration, bool waitForEachRefresh, TimeProvider time)
{
    private readonly Lock _lock = new();
    private Task<Kept<T>>? _refresh;
    private bool _refreshAgain;
    private Kept<T>? _kept;
    private long _refreshedAt;

    public Task<Kept<T>> GetAsync()
    {
        lock (_lock)
        {
            if (_kept is { } kept && time.GetElapsedTime(_refreshedAt) < cacheDuration)
            {
                return Task.FromResult(kept);
            }

            var refresh = _refresh ??= Task.Run(RefreshAsync);
            return !waitForEachRefresh && _kept is { } stale ? Task.FromResult(stale) : refresh;
        }
    }

    /// <summary>
    /// Starts a refresh now, also within <c>CacheDuration</c>, after a change of the stored state (D437). A refresh that runs
    /// at that time can read the store before the change, so it starts one more refresh at its end.
    /// </summary>
    public void Refresh()
    {
        lock (_lock)
        {
            if (_refresh is null)
            {
                _refresh = Task.Run(RefreshAsync);
            }
            else
            {
                _refreshAgain = true;
            }
        }
    }

    private async Task<Kept<T>> RefreshAsync()
    {
        var loaded = await Boundary.RunAsync(static load => load(CancellationToken.None), load, CancellationToken.None);
        lock (_lock)
        {
            var kept = loaded.IsFailure
                ? (_kept ?? new Kept<T>(default!, ReadAtUtc: null, StoreError: null)) with { StoreError = loaded.Failure.Type }
                : new Kept<T>(loaded.Value, time.GetUtcNowDateTime(), StoreError: null);
            _kept = kept;
            _refreshedAt = time.GetTimestamp();
            _refresh = _refreshAgain ? Task.Run(RefreshAsync) : null;
            _refreshAgain = false;
            return kept;
        }
    }
}

/// <summary>The kept result of a check that reads a store (D434).</summary>
/// <param name="Value">The value of the last read with no error. Only valid when <paramref name="ReadAtUtc"/> is not null.</param>
/// <param name="ReadAtUtc">The time of the last read with no error, or null when each read failed.</param>
/// <param name="StoreError">The error of the last refresh, or null after a read with no error.</param>
internal sealed record Kept<T>(T Value, DateTime? ReadAtUtc, FailureType? StoreError);
