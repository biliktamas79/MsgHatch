using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Health;

/// <summary>
/// The result cache of a check that reads a store (D434). A run within <c>CacheDuration</c> of the last refresh gives the
/// kept result. A later run starts one refresh, and the runs during that refresh share it. With
/// <c>waitForEachRefresh</c>, each such run waits for the refresh, as a store check does, so a store that does not answer
/// shows at the timeout of the check. Else only a run with no kept result waits, and the other runs give the kept result
/// with no wait, as the backlog check and a channel check do. A refresh with an error keeps the last value with the error.
/// A refresh runs inside <see cref="Boundary"/>, and uses no token of a run. A refresh waits for its load at most
/// 30 seconds (D574). At the limit, it ends with <see cref="FailureTypes.Unavailable"/>, and the load keeps running with
/// no token. While it runs, no refresh starts a new load, and its result becomes the kept result at its end.
/// </summary>
// ponytail: a cache in each check, one shared snapshot of the stores if many checks load them
internal sealed class KeptRefresh<T>(Func<CancellationToken, ValueTask<FailureOr<T>>> load, TimeSpan cacheDuration, bool waitForEachRefresh, TimeProvider time)
{
    private static readonly TimeSpan _loadLimit = TimeSpan.FromSeconds(30);

    private readonly Lock _lock = new();
    private Task<Kept<T>>? _refresh;
    private bool _refreshAgain;
    private bool _loadRunsAfterTheLimit;
    private Kept<T>? _kept;
    private long _refreshedAt;

    public Task<Kept<T>> GetAsync()
    {
        lock (_lock)
        {
            if (_kept is { } kept && (_loadRunsAfterTheLimit || time.GetElapsedTime(_refreshedAt) < cacheDuration))
            {
                return Task.FromResult(kept);
            }

            var refresh = _refresh ??= StartRefresh();
            return !waitForEachRefresh && _kept is { } stale ? Task.FromResult(stale) : refresh;
        }
    }

    /// <summary>
    /// Starts a refresh now, also within <c>CacheDuration</c>, after a change of the stored state (D437). A load that runs
    /// at that time can read the store before the change, so it starts one more refresh at its end.
    /// </summary>
    public void Refresh()
    {
        lock (_lock)
        {
            if (_refresh is null && !_loadRunsAfterTheLimit)
            {
                _refresh = StartRefresh();
            }
            else
            {
                _refreshAgain = true;
            }
        }
    }

    /// <summary>Starts the load out of the lock, and gives the refresh, which ends at the end of the load or at the limit.</summary>
    private Task<Kept<T>> StartRefresh()
    {
        var refresh = new TaskCompletionSource<Kept<T>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Task.Run(() => LoadAsync(refresh));
        return refresh.Task;
    }

    /// <summary>
    /// The limit starts before the load, and its callback ends the refresh in the cancel of the timer, so the clock decides
    /// whether the load or the limit comes first. The dispose of the callback waits for a callback that runs, so the
    /// callback never runs after the keep of the load.
    /// </summary>
    private async Task LoadAsync(TaskCompletionSource<Kept<T>> refresh)
    {
        using var limit = new CancellationTokenSource(_loadLimit, time);
        FailureOr<T> loaded;
        using (limit.Token.Register(() => EndAtTheLimit(refresh)))
        {
            loaded = await Boundary.RunAsync(static load => load(CancellationToken.None), load, CancellationToken.None);
        }

        Keep(loaded, refresh);
    }

    private void Keep(FailureOr<T> loaded, TaskCompletionSource<Kept<T>> refresh)
    {
        lock (_lock)
        {
            var kept = loaded.IsFailure ? KeptWith(loaded.Failure.Type) : new Kept<T>(loaded.Value, time.GetUtcNowDateTime(), StoreError: null);
            _kept = kept;
            _refreshedAt = time.GetTimestamp();
            _loadRunsAfterTheLimit = false;
            _refresh = _refreshAgain ? StartRefresh() : null;
            _refreshAgain = false;
            refresh.TrySetResult(kept);
        }
    }

    private void EndAtTheLimit(TaskCompletionSource<Kept<T>> refresh)
    {
        lock (_lock)
        {
            var kept = KeptWith(FailureTypes.Unavailable);
            _kept = kept;
            _loadRunsAfterTheLimit = true;
            _refresh = null;
            refresh.SetResult(kept);
        }
    }

    private Kept<T> KeptWith(FailureType storeError) => (_kept ?? new Kept<T>(default!, ReadAtUtc: null, StoreError: null)) with { StoreError = storeError };
}

/// <summary>The kept result of a check that reads a store (D434).</summary>
/// <param name="Value">The value of the last read with no error. Only valid when <paramref name="ReadAtUtc"/> is not null.</param>
/// <param name="ReadAtUtc">The time of the last read with no error, or null when each read failed.</param>
/// <param name="StoreError">The error of the last refresh, or null after a read with no error.</param>
internal sealed record Kept<T>(T Value, DateTime? ReadAtUtc, FailureType? StoreError);
