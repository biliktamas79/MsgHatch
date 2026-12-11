using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Domain.Persistence;

/// <summary>
/// The part that both dispatch composites share (D125, section 4.5): one store for each key, the claim that asks the
/// store of <see cref="TenantKey.None"/> and then the stores of the tenants in turn, and the calls of all stores. It
/// keeps the next due time of each tenant and lane, which is a channel of the outbox or the inbox, and a claim skips a
/// tenant whose next due time is later than now. Each <c>MaxPollInterval</c>, one claim of a lane asks all tenants.
/// </summary>
/// <typeparam name="TStore">The dispatch store of one key.</typeparam>
// ponytail: a sweep asks each tenant store, a shared claim index or a dispatcher for each group of tenants if there are many tenants
internal sealed class TenantDispatch<TStore>(
    ITenantSource tenants, Func<TenantKey, TStore> storeOf, TimeSpan maxPollInterval, ILogger logger)
    where TStore : class
{
    private readonly ConcurrentDictionary<TenantKey, TStore> _stores = new();
    private readonly Lock _lock = new();
    private readonly Dictionary<TenantKey, DueTimes> _dueTimes = [];
    private readonly Dictionary<string, DateTime> _sweptAtUtc = [];
    private readonly Dictionary<string, TenantId> _lastGivers = [];
    private readonly HashSet<TenantKey> _failedChecks = [];

    public TStore StoreOf(TenantKey key) => _stores.GetOrAdd(key, storeOf);

    /// <summary>
    /// A tenant store of this process added or retried messages, or a try gave a next try time, so the next claim of
    /// each lane asks the tenant.
    /// </summary>
    public void ForgetNextDue(TenantKey key)
    {
        lock (_lock)
        {
            var times = DueTimesOf(key);
            times.Version++;
            times.NextDueAtUtc.Clear();
        }
    }

    public async ValueTask<FailureOr<ClaimResult<T>>> ClaimAsync<T>(
        string lane, int maxCount, DateTime nowUtc, Func<TStore, int, ValueTask<FailureOr<ClaimResult<T>>>> claim, CancellationToken ct)
    {
        var listed = await tenants.GetTenantsAsync(ct);
        if (listed.IsFailure)
        {
            return listed.Failure;
        }

        var system = await claim(StoreOf(TenantKey.None), maxCount);
        if (system.IsFailure || system.Value.Down is not null)
        {
            return system;
        }

        List<T> messages = [.. system.Value.Messages];
        var nextDueAtUtc = system.Value.NextDueAtUtc;
        var sweep = StartsSweep(lane, nowUtc);
        var tenantsInTurn = listed.Value;
        var first = TurnAfterLastGiver(lane, tenantsInTurn);
        for (var turn = 0; turn < tenantsInTurn.Count; turn++)
        {
            if (messages.Count >= maxCount)
            {
                return new ClaimResult<T>(messages, nowUtc);
            }

            var tenant = tenantsInTurn[(first + turn) % tenantsInTurn.Count];
            var key = TenantKey.For(tenant);
            var (skip, knownNextDueAtUtc, version) = Check(key, lane, nowUtc, sweep);
            if (skip)
            {
                nextDueAtUtc = Earliest(nextDueAtUtc, knownNextDueAtUtc);
                continue;
            }

            FailureOr<ClaimResult<T>> result;
            try
            {
                result = await ClaimOfOneTenantAsync(claim, key, maxCount - messages.Count, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested && messages.Count > 0)
            {
                return new ClaimResult<T>(messages, nextDueAtUtc);
            }

            if (result.IsFailure && result.Failure.Type == FailureTypes.OperationCancelled)
            {
                return ClaimedBeforeTheCancel(messages, nextDueAtUtc, result.Failure);
            }

            if (result.IsFailure)
            {
                LogSkippedTenant(tenant, lane, result.Failure);
                continue;
            }

            Remember(key, lane, result.Value.NextDueAtUtc, version);
            nextDueAtUtc = Earliest(nextDueAtUtc, result.Value.NextDueAtUtc);
            messages.AddRange(result.Value.Messages);
            RecordGiver(lane, tenant, result.Value.Messages.Count);
        }

        return new ClaimResult<T>(messages, nextDueAtUtc);
    }

    /// <summary>
    /// The claim of a tenant was cancelled at the stop. The messages that the round claimed from the tenants before it stay
    /// with the loop, which releases them (D464, D465). With no such message, the claim gives the cancel.
    /// </summary>
    private static FailureOr<ClaimResult<T>> ClaimedBeforeTheCancel<T>(List<T> messages, DateTime? nextDueAtUtc, Failure cancel) =>
        messages.Count > 0 ? new ClaimResult<T>(messages, nextDueAtUtc) : cancel;

    /// <summary>Calls each store, the store of <see cref="TenantKey.None"/> first, and stops at the first error.</summary>
    public async ValueTask<FailureOr<List<T>>> CollectAsync<T>(Func<TStore, ValueTask<FailureOr<IReadOnlyList<T>>>> call, CancellationToken ct)
    {
        var keys = await KeysAsync(ct);
        if (keys.IsFailure)
        {
            return keys.Failure;
        }

        List<T> items = [];
        foreach (var key in keys.Value)
        {
            var result = await call(StoreOf(key));
            if (result.IsFailure)
            {
                return result.Failure;
            }

            items.AddRange(result.Value);
        }

        return items;
    }

    /// <summary>
    /// Deletes in each store, the store of <see cref="TenantKey.None"/> first, until <paramref name="maxCount"/> messages
    /// in total, and stops at the first error. A store gets the count that is left.
    /// </summary>
    public async ValueTask<FailureOr<int>> DeleteAsync(int maxCount, Func<TStore, int, ValueTask<FailureOr<int>>> delete, CancellationToken ct)
    {
        var keys = await KeysAsync(ct);
        if (keys.IsFailure)
        {
            return keys.Failure;
        }

        var deleted = 0;
        foreach (var key in keys.Value)
        {
            var result = await delete(StoreOf(key), maxCount - deleted);
            if (result.IsFailure)
            {
                return result.Failure;
            }

            deleted += result.Value;
            if (deleted >= maxCount)
            {
                break;
            }
        }

        return deleted;
    }

    /// <summary>
    /// Releases each message in the store of its tenant (D457): each store gets only the messages of its key, and the
    /// counts add up. The next claim of each lane asks each tenant with a released message again. It calls each store at
    /// the same time, so a store that does not answer holds no other store (D465). An exception of a store is the error of
    /// its key. After each call ends, it gives the first error in the order of the keys.
    /// </summary>
    public async ValueTask<FailureOr<int>> ReleaseAsync<T>(
        IReadOnlyList<T> messages, Func<T, TenantId?> tenantOf, Func<TStore, IReadOnlyList<T>, ValueTask<FailureOr<int>>> release)
    {
        ArgumentNullException.ThrowIfNull(messages);
        IGrouping<TenantKey, T>[] groups = [.. messages.GroupBy(message => TenantKey.For(tenantOf(message)))];
        var results = await Task.WhenAll(groups.Select(group => ReleaseInTheStoreOfAsync(group.Key, [.. group], release)));
        var released = 0;
        Failure? firstError = null;
        for (var position = 0; position < groups.Length; position++)
        {
            var result = results[position];
            if (result.IsFailure)
            {
                firstError ??= result.Failure;
                continue;
            }

            released += result.Value;
            if (result.Value > 0)
            {
                ForgetNextDue(groups[position].Key);
            }
        }

        return firstError is null ? released : firstError;
    }

    private async Task<FailureOr<int>> ReleaseInTheStoreOfAsync<T>(
        TenantKey key, IReadOnlyList<T> messages, Func<TStore, IReadOnlyList<T>, ValueTask<FailureOr<int>>> release)
    {
        try
        {
            return await release(StoreOf(key), messages);
        }
        catch (Exception exception)
        {
            return Boundary.FailureOf(exception);
        }
    }

    /// <summary>
    /// Checks the store of each storage, the store of <see cref="TenantKey.None"/> first (D441). A store that throws counts as
    /// a failed storage with <see cref="FailureTypes.Exception"/>. A tenant source that fails counts as a failure of the system
    /// storage, because the system storage holds the tenant list (D431). It writes the event 1505 when the store of a tenant
    /// starts to fail, and the event 1506 when it passes again (D438).
    /// </summary>
    // ponytail: one storage after the other, checks at the same time with a limit if many tenant storages make the check slow
    public async ValueTask<StorageCheck> CheckEachAsync(Func<TStore, ValueTask<Failure?>> check, CancellationToken ct)
    {
        var system = await CheckOneAsync(check, TenantKey.None, ct);
        var listed = await tenants.GetTenantsAsync(ct);
        if (listed.IsFailure)
        {
            return new StorageCheck(1, system is null ? 0 : 1, SystemFailed: true, system ?? listed.Failure);
        }

        var (failed, firstError) = system is null ? (0, (Failure?)null) : (1, system);
        foreach (var tenant in listed.Value)
        {
            var error = await CheckOneAsync(check, TenantKey.For(tenant), ct);
            RecordCheck(tenant, error);
            if (error is not null)
            {
                failed++;
                firstError ??= error;
            }
        }

        return new StorageCheck(listed.Value.Count + 1, failed, SystemFailed: system is not null, firstError);
    }

    private async ValueTask<Failure?> CheckOneAsync(Func<TStore, ValueTask<Failure?>> check, TenantKey key, CancellationToken ct)
    {
        try
        {
            return await check(StoreOf(key));
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && ct.IsCancellationRequested))
        {
            return Boundary.FailureOf(exception);
        }
    }

    /// <summary>Logs only a change of the check of a tenant store, so a failed storage gives one record when it starts to fail and one when it recovers.</summary>
    private void RecordCheck(TenantId tenant, Failure? error)
    {
        var key = TenantKey.For(tenant);
        bool changed;
        lock (_lock)
        {
            changed = error is null ? _failedChecks.Remove(key) : _failedChecks.Add(key);
        }

        if (!changed)
        {
            return;
        }

        if (error is null)
        {
            logger.TenantStoreCheckPassed(tenant.Value);
        }
        else
        {
            var level = FailureLogLevels.For(error);
            logger.TenantStoreCheckFailed(level, tenant.Value, error.Type.Code, error.Type.Name, error.Message);
        }
    }

    private async ValueTask<FailureOr<IReadOnlyList<TenantKey>>> KeysAsync(CancellationToken ct)
    {
        var listed = await tenants.GetTenantsAsync(ct);
        return listed.IsFailure
            ? listed.Failure
            : FailureOr<IReadOnlyList<TenantKey>>.ForValue([TenantKey.None, .. listed.Value.Select(static tenant => TenantKey.For(tenant))]);
    }

    private bool StartsSweep(string lane, DateTime nowUtc)
    {
        lock (_lock)
        {
            if (_sweptAtUtc.TryGetValue(lane, out var sweptAtUtc) && nowUtc - sweptAtUtc < maxPollInterval)
            {
                return false;
            }

            _sweptAtUtc[lane] = nowUtc;
            return true;
        }
    }

    private int TurnAfterLastGiver(string lane, IReadOnlyList<TenantId> tenantsInTurn)
    {
        lock (_lock)
        {
            if (!_lastGivers.TryGetValue(lane, out var lastGiver))
            {
                return 0;
            }

            for (var turn = 0; turn < tenantsInTurn.Count; turn++)
            {
                if (tenantsInTurn[turn] == lastGiver)
                {
                    return turn + 1;
                }
            }

            return 0;
        }
    }

    private void RecordGiver(string lane, TenantId tenant, int givenCount)
    {
        if (givenCount == 0)
        {
            return;
        }

        lock (_lock)
        {
            _lastGivers[lane] = tenant;
        }
    }

    private (bool Skip, DateTime? NextDueAtUtc, int Version) Check(TenantKey key, string lane, DateTime nowUtc, bool sweep)
    {
        lock (_lock)
        {
            var times = DueTimesOf(key);
            var known = times.NextDueAtUtc.TryGetValue(lane, out var nextDueAtUtc);
            return (!sweep && known && !(nextDueAtUtc <= nowUtc), nextDueAtUtc, times.Version);
        }
    }

    /// <summary>Keeps the next due time of a claim, unless a change of the tenant came while the claim ran.</summary>
    private void Remember(TenantKey key, string lane, DateTime? nextDueAtUtc, int versionBeforeClaim)
    {
        lock (_lock)
        {
            var times = DueTimesOf(key);
            if (times.Version == versionBeforeClaim)
            {
                times.NextDueAtUtc[lane] = nextDueAtUtc;
            }
        }
    }

    /// <summary>
    /// Claims from the store of one tenant, and gives an exception of the store as its error, so that the claim skips only
    /// this tenant and claims the other tenants (A-10).
    /// </summary>
    private async ValueTask<FailureOr<ClaimResult<T>>> ClaimOfOneTenantAsync<T>(
        Func<TStore, int, ValueTask<FailureOr<ClaimResult<T>>>> claim, TenantKey key, int maxCount, CancellationToken ct)
    {
        try
        {
            return await claim(StoreOf(key), maxCount);
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && ct.IsCancellationRequested))
        {
            return Boundary.FailureOf(exception);
        }
    }

    private void LogSkippedTenant(TenantId tenant, string lane, Failure error)
    {
        var level = FailureLogLevels.For(error);
        var channel = lane.Length == 0 ? null : lane;
        logger.TenantClaimFailed(level, tenant.Value, channel, error.Type.Code, error.Type.Name, error.Message);
    }

    private DueTimes DueTimesOf(TenantKey key)
    {
        if (!_dueTimes.TryGetValue(key, out var times))
        {
            times = new DueTimes();
            _dueTimes.Add(key, times);
        }

        return times;
    }

    private static DateTime? Earliest(DateTime? first, DateTime? second) =>
        first is null ? second : second is null || first <= second ? first : second;

    /// <summary>
    /// The known next due time of each lane of one tenant: absent when the next claim must ask the tenant, and null
    /// when the tenant has no pending message. The version changes with each change of the tenant.
    /// </summary>
    private sealed class DueTimes
    {
        public int Version { get; set; }

        public Dictionary<string, DateTime?> NextDueAtUtc { get; } = [];
    }
}

/// <summary>The result of the health check of each storage of a dispatch composite (D441).</summary>
/// <param name="Storages">The number of the checked storages, the system storage included.</param>
/// <param name="Failed">The number of the storages whose store failed its check.</param>
/// <param name="SystemFailed">True when the store of the system storage or the tenant source failed.</param>
/// <param name="FirstError">The first error, or null when each store answers.</param>
internal readonly record struct StorageCheck(int Storages, int Failed, bool SystemFailed, Failure? FirstError)
{
    /// <summary>The check of a host with one storage, the system storage.</summary>
    public static StorageCheck OfOne(Failure? error) => new(1, error is null ? 0 : 1, SystemFailed: error is not null, error);
}
