using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions.Caching;

/// <summary>
/// The caching wrapper of a subscription store (section 4.15, D38). It caches the subscriptions of one message type and
/// one owner in one entry, also an empty list, and reads all missing owners with one store call. After each change
/// through the store, it removes the entries of the owner of the change. A backend error never fails a call.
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
    : ISubscriptionStore
{
    private const int _generationCount = 256;

    private readonly long[] _generations = new long[_generationCount];

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(companies);
        ArgumentNullException.ThrowIfNull(users);
        var found = new List<Subscription>();
        var missing = await ReadAsync(type, SubscriptionOwner.Default, found, missing: null, ct);
        for (var index = 0; index < companies.Count; index++)
        {
            missing = await ReadAsync(type, SubscriptionOwner.ForCompany(companies[index]), found, missing, ct);
        }

        for (var index = 0; index < users.Count; index++)
        {
            missing = await ReadAsync(type, SubscriptionOwner.ForUser(users[index]), found, missing, ct);
        }

        var missingCount = missing?.Count ?? 0;
        logger.FindForDeliveryCached(1 + companies.Count + users.Count - missingCount, missingCount, type.Name, key.Tenant?.Value);
        return missing is null ? found : await ReadMissingOwnersAsync(type, missing, found, ct);
    }

    public ValueTask<FailureOr<SubscriptionPage>> QueryAsync(SubscriptionQuery query, CancellationToken ct) => inner.QueryAsync(query, ct);

    public ValueTask<FailureOr<IReadOnlyList<SubscriptionCount>>> CountAsync(SubscriptionQuery query, CancellationToken ct) => inner.CountAsync(query, ct);

    public ValueTask<FailureOr<Subscription?>> GetAsync(Guid id, CancellationToken ct) => inner.GetAsync(id, ct);

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> AddAsync(Subscription subscription, CancellationToken ct)
    {
        var error = await inner.AddAsync(subscription, ct);
        if (error is null)
        {
            await ChangedAsync(subscription.Owner, ct);
        }

        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> UpdateAsync(Subscription subscription, int expectedRevision, CancellationToken ct)
    {
        var error = await inner.UpdateAsync(subscription, expectedRevision, ct);
        if (error is null)
        {
            await ChangedAsync(subscription.Owner, ct);
        }

        return error;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<Failure?> DeleteAsync(Guid id, CancellationToken ct)
    {
        var stored = await inner.GetAsync(id, ct);
        if (stored.IsFailure)
        {
            return stored.Failure;
        }

        var error = await inner.DeleteAsync(id, ct);
        if (error is null && stored.Value is { } subscription)
        {
            await ChangedAsync(subscription.Owner, ct);
        }

        return error;
    }

    /// <summary>
    /// Adds the cached subscriptions of the owner to <paramref name="found"/>. On a miss, it gives
    /// <paramref name="missing"/> with the owner, and makes that list at the first miss (D282).
    /// </summary>
    private async ValueTask<List<SubscriptionOwner>?> ReadAsync(
        MessageType type, SubscriptionOwner owner, List<Subscription> found, List<SubscriptionOwner>? missing, CancellationToken ct)
    {
        var cached = await backend.TryGetAsync(keys.Key(type, owner), ct);
        if (cached.IsFailure)
        {
            LogBackendFailure(nameof(backend.TryGetAsync), type, owner, cached.Failure);
        }

        if (cached.IsFailure || cached.Value is null)
        {
            (missing ??= []).Add(owner);
        }
        else
        {
            found.AddRange(cached.Value);
        }

        return missing;
    }

    private async ValueTask<FailureOr<IReadOnlyList<Subscription>>> ReadMissingOwnersAsync(
        MessageType type, List<SubscriptionOwner> missing, List<Subscription> found, CancellationToken ct)
    {
        CompanyId[] companies = [.. missing.Where(static owner => owner.Company is not null).Select(static owner => owner.Company!.Value)];
        UserId[] users = [.. missing.Where(static owner => owner.User is not null).Select(static owner => owner.User!.Value)];
        long[] generations = [.. missing.Select(GenerationOf)];
        var stored = await inner.FindForDeliveryAsync(type, companies, users, ct);
        if (stored.IsFailure)
        {
            return stored.Failure;
        }

        var byOwner = stored.Value.ToLookup(static subscription => subscription.Owner);
        for (var index = 0; index < missing.Count; index++)
        {
            var owner = missing[index];
            Subscription[] ofOwner = [.. byOwner[owner]];
            found.AddRange(ofOwner);
            await SetAsync(type, owner, ofOwner, ct);
            if (GenerationOf(owner) != generations[index])
            {
                await RemoveOwnerAsync(owner, ct);
            }
        }

        return found;
    }

    /// <summary>
    /// Counts the change of an owner before it removes its entries. A read sets its list before it compares the generation,
    /// so either the read sees the new generation, or this remove comes after the set of the read.
    /// </summary>
    private ValueTask ChangedAsync(SubscriptionOwner owner, CancellationToken ct)
    {
        Interlocked.Increment(ref _generations[StripeOf(owner)]);
        return RemoveOwnerAsync(owner, ct);
    }

    private long GenerationOf(SubscriptionOwner owner) => Volatile.Read(ref _generations[StripeOf(owner)]);

    private static int StripeOf(SubscriptionOwner owner) => (int)((uint)owner.GetHashCode() % _generationCount);

    private async ValueTask SetAsync(MessageType type, SubscriptionOwner owner, Subscription[] subscriptions, CancellationToken ct)
    {
        var error = await backend.SetAsync(keys.Key(type, owner), subscriptions, [keys.TenantTag, keys.OwnerTag(owner)], expiration, ct);
        if (error is not null)
        {
            LogBackendFailure(nameof(backend.SetAsync), type, owner, error);
        }
    }

    private async ValueTask RemoveOwnerAsync(SubscriptionOwner owner, CancellationToken ct)
    {
        var error = await backend.RemoveByTagAsync(keys.OwnerTag(owner), ct);
        if (error is not null)
        {
            LogBackendFailure(nameof(backend.RemoveByTagAsync), type: null, owner, error);
        }
    }

    private void LogBackendFailure(string operation, MessageType? type, SubscriptionOwner owner, Failure error) =>
        logger.BackendFailed(
            operation, type?.Name, owner.Company?.Value, owner.User?.Value, key.Tenant?.Value, error.Type.Code, error.Type.Name,
            error.Message);
}
