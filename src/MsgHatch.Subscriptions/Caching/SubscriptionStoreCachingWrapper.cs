using System.Buffers;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.Caching;

/// <summary>
/// The caching wrapper of a subscription store (section 4.15, D38). It caches the subscriptions of one message type and
/// one owner in one entry, also an empty list. It reads the keys of all owners of a call with one backend call, and the
/// missing owners with one store call, and it sets their lists with one backend call (D553). After each change through
/// the store that started, also after an error, an exception, or a cancel, it removes the entries of the owner of the change (D570). A backend error never fails a call.
/// A change also counts a generation of its owner, so a read that started before the change removes the old list that it
/// set (C-4). Owners share the generations of <see cref="_generationCount"/> stripes, so a change of another owner can
/// only remove an entry that a read can read again.
/// </summary>
internal sealed class SubscriptionStoreCachingWrapper(
    ISubscriptionStore inner,
    ISubscriptionCacheBackend backend,
    SubscriptionCacheKeys keys,
    TimeSpan expiration,
    TenantKey key,
    ILogger<SubscriptionStoreCachingWrapper> logger)
    : DisposeForwarding(inner), ISubscriptionStore, IUncachedSubscriptionReads
{
    private const int _generationCount = 256;

    private readonly long[] _generations = new long[_generationCount];

    /// <summary>Reads the store below this wrapper, with no read and no set of the cache (D559).</summary>
    public ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryUncachedAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct) =>
        inner.FindForDeliveryAsync(type, companies, users, ct);

    /// <summary>
    /// Reads the keys of the default owner, each company, and each user with one backend call, in two arrays of the pool,
    /// which it gives back cleared after the call (D553).
    /// </summary>
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(companies);
        ArgumentNullException.ThrowIfNull(users);
        var owners = new Owners(companies, users);
        var ownerKeys = ArrayPool<string>.Shared.Rent(owners.Count);
        var cached = ArrayPool<IReadOnlyList<Subscription>?>.Shared.Rent(owners.Count);
        try
        {
            for (var index = 0; index < owners.Count; index++)
            {
                ownerKeys[index] = keys.Key(type, owners[index]);
            }

            var failure = await backend.TryGetManyAsync(ownerKeys.AsMemory(0, owners.Count), cached.AsMemory(0, owners.Count), ct);
            if (failure is not null)
            {
                if (IsCancelOf(failure, ct))
                {
                    return failure;
                }

                LogBackendFailure(nameof(backend.TryGetManyAsync), type, owner: null, failure);
            }

            var found = new List<Subscription>();
            List<int>? missing = null;
            for (var index = 0; index < owners.Count; index++)
            {
                if (failure is null && cached[index] is { } subscriptions)
                {
                    found.AddRange(subscriptions);
                }
                else
                {
                    (missing ??= []).Add(index);
                }
            }

            var missingCount = missing?.Count ?? 0;
            logger.FindForDeliveryCached(owners.Count - missingCount, missingCount, type.Name, key.Tenant?.Value);
            return missing is null ? found : await ReadMissingOwnersAsync(type, owners, ownerKeys, missing, found, ct);
        }
        finally
        {
            ArrayPool<string>.Shared.Return(ownerKeys, clearArray: true);
            ArrayPool<IReadOnlyList<Subscription>?>.Shared.Return(cached, clearArray: true);
        }
    }

    public ValueTask<FailureOr<SubscriptionPage>> QueryAsync(SubscriptionQuery query, CancellationToken ct) => inner.QueryAsync(query, ct);

    public ValueTask<FailureOr<IReadOnlyList<SubscriptionCount>>> CountAsync(SubscriptionQuery query, CancellationToken ct) => inner.CountAsync(query, ct);

    public ValueTask<FailureOr<Subscription?>> GetAsync(Guid id, CancellationToken ct) => inner.GetAsync(id, ct);

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> AddAsync(Subscription subscription, CancellationToken ct)
    {
        try
        {
            return await inner.AddAsync(subscription, ct);
        }
        finally
        {
            await ChangedAsync(subscription.Owner);
        }
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> UpdateAsync(Subscription subscription, int expectedRevision, CancellationToken ct)
    {
        try
        {
            return await inner.UpdateAsync(subscription, expectedRevision, ct);
        }
        finally
        {
            await ChangedAsync(subscription.Owner);
        }
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> DeleteAsync(Guid id, CancellationToken ct)
    {
        var stored = await inner.GetAsync(id, ct);
        if (stored.IsFailure)
        {
            return stored.Failure;
        }

        if (stored.Value is not { } subscription)
        {
            return await inner.DeleteAsync(id, ct);
        }

        try
        {
            return await inner.DeleteAsync(id, ct);
        }
        finally
        {
            await ChangedAsync(subscription.Owner);
        }
    }

    /// <summary>
    /// Reads the missing owners with one store call, and sets the list of each one, also an empty list, with one backend
    /// call. A read sets its lists before it compares the generations, and then removes the entry of each owner whose
    /// generation changed during the read (C-4).
    /// </summary>
    private async ValueTask<FailureOr<IReadOnlyList<Subscription>>> ReadMissingOwnersAsync(
        MessageType type, Owners owners, string[] ownerKeys, List<int> missing, List<Subscription> found, CancellationToken ct)
    {
        var missingOwners = new SubscriptionOwner[missing.Count];
        for (var index = 0; index < missing.Count; index++)
        {
            missingOwners[index] = owners[missing[index]];
        }

        CompanyId[] companies = [.. missingOwners.Where(static owner => owner.Company is not null).Select(static owner => owner.Company!.Value)];
        UserId[] users = [.. missingOwners.Where(static owner => owner.User is not null).Select(static owner => owner.User!.Value)];
        long[] generations = [.. missingOwners.Select(GenerationOf)];
        var stored = await inner.FindForDeliveryAsync(type, companies, users, ct);
        if (stored.IsFailure)
        {
            return stored.Failure;
        }

        var byOwner = stored.Value.ToLookup(static subscription => subscription.Owner);
        var entries = new SubscriptionCacheEntry[missingOwners.Length];
        for (var index = 0; index < missingOwners.Length; index++)
        {
            var owner = missingOwners[index];
            Subscription[] ofOwner = [.. byOwner[owner]];
            found.AddRange(ofOwner);
            entries[index] = new SubscriptionCacheEntry(ownerKeys[missing[index]], ofOwner, [keys.TenantTag, keys.OwnerTag(owner)]);
        }

        var failure = await backend.SetManyAsync(entries, expiration, ct);
        if (failure is not null && !IsCancelOf(failure, ct))
        {
            LogBackendFailure(nameof(backend.SetManyAsync), type, owner: null, failure);
        }

        for (var index = 0; index < missingOwners.Length; index++)
        {
            if (GenerationOf(missingOwners[index]) != generations[index])
            {
                await RemoveOwnerAsync(missingOwners[index]);
            }
        }

        return found;
    }

    /// <summary>
    /// Counts the change of an owner before it removes its entries. A read sets its list before it compares the generation,
    /// so either the read sees the new generation, or this remove comes after the set of the read.
    /// </summary>
    private ValueTask ChangedAsync(SubscriptionOwner owner)
    {
        Interlocked.Increment(ref _generations[StripeOf(owner)]);
        return RemoveOwnerAsync(owner);
    }

    private long GenerationOf(SubscriptionOwner owner) => Volatile.Read(ref _generations[StripeOf(owner)]);

    private static int StripeOf(SubscriptionOwner owner) => (int)((uint)owner.GetHashCode() % _generationCount);

    /// <summary>Removes the entries of an owner with a token that cannot be cancelled, so a cancel never leaves an old entry (D570).</summary>
    private async ValueTask RemoveOwnerAsync(SubscriptionOwner owner)
    {
        var error = await backend.RemoveByTagAsync(keys.OwnerTag(owner), CancellationToken.None);
        if (error is not null)
        {
            LogBackendFailure(nameof(backend.RemoveByTagAsync), type: null, owner, error);
        }
    }

    /// <summary>True for the cancel of the caller that a backend call gives: no backend failed, and the call stops (D571).</summary>
    private static bool IsCancelOf(Failure failure, CancellationToken ct) =>
        failure.Type == FailureTypes.OperationCancelled && ct.IsCancellationRequested;

    /// <summary>Logs a failed backend call. A call for the keys of many owners logs no owner (D553).</summary>
    private void LogBackendFailure(string operation, MessageType? type, SubscriptionOwner? owner, Failure error) =>
        logger.BackendFailed(
            operation, type?.Name, owner?.Company?.Value, owner?.User?.Value, key.Tenant?.Value, error.Type.Code, error.Type.Name,
            error.Message);

    /// <summary>The owners of a call by index: the default owner, then each company, then each user (D282).</summary>
    private readonly struct Owners(IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users)
    {
        public int Count => 1 + companies.Count + users.Count;

        public SubscriptionOwner this[int index] =>
            index == 0 ? SubscriptionOwner.Default
            : index <= companies.Count ? SubscriptionOwner.ForCompany(companies[index - 1])
            : SubscriptionOwner.ForUser(users[index - 1 - companies.Count]);
    }
}
