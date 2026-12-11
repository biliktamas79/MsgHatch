using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;

namespace MsgHatch.Subscriptions;

/// <summary>
/// A subscription store in memory, for a host with no database. It is not durable. <c>UseInMemorySubscriptionStore</c>
/// gives each tenant key its own instance (D116, D126). It is thread-safe.
/// </summary>
public sealed class InMemorySubscriptionStore : ISubscriptionStore
{
    private readonly Lock _lock = new();
    private readonly List<Subscription> _subscriptions = [];

    /// <summary>Makes an empty store.</summary>
    public InMemorySubscriptionStore()
    {
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<Subscription>>> FindForDeliveryAsync(
        MessageType type, IReadOnlyList<CompanyId> companies, IReadOnlyList<UserId> users, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(companies);
        ArgumentNullException.ThrowIfNull(users);
        return Matching(subscription => subscription.Type == type && subscription.Owner.Level switch
        {
            SubscriptionLevel.Default => true,
            SubscriptionLevel.Company => companies.Contains(subscription.Owner.Company!.Value),
            _ => users.Contains(subscription.Owner.User!.Value),
        });
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<SubscriptionPage>> QueryAsync(SubscriptionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        lock (_lock)
        {
            return ValueTask.FromResult(FailureOr<SubscriptionPage>.ForValue(SubscriptionPage.Of(_subscriptions.FindAll(query.Matches), query)));
        }
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<SubscriptionCount>>> CountAsync(SubscriptionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        lock (_lock)
        {
            return ValueTask.FromResult(FailureOr<IReadOnlyList<SubscriptionCount>>.ForValue(SubscriptionCount.Of(_subscriptions.FindAll(query.Matches))));
        }
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<Subscription?>> GetAsync(Guid id, CancellationToken ct)
    {
        lock (_lock)
        {
            return ValueTask.FromResult(FailureOr<Subscription?>.ForValue(_subscriptions.Find(subscription => subscription.Id == id)));
        }
    }

    /// <inheritdoc />
    public ValueTask<Failure?> AddAsync(Subscription subscription, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        lock (_lock)
        {
            if (ConflictsWithASubscriptionOfTheOwner(subscription))
            {
                return ValueTask.FromResult<Failure?>(ConflictWithTheOwner(subscription));
            }

            _subscriptions.Add(subscription);
            return ValueTask.FromResult<Failure?>(null);
        }
    }

    /// <inheritdoc />
    public ValueTask<Failure?> UpdateAsync(Subscription subscription, int expectedRevision, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        lock (_lock)
        {
            var index = _subscriptions.FindIndex(stored => stored.Id == subscription.Id);
            Failure? error =
                index < 0 ? new Failure(FailureTypes.NotFound, $"The store has no subscription with the id {subscription.Id}.")
                : _subscriptions[index].Revision != expectedRevision
                    ? new Failure(FailureTypes.Conflict, $"The stored revision of subscription {subscription.Id} is {_subscriptions[index].Revision}, not the expected {expectedRevision}. Read the subscription again.")
                : ConflictsWithASubscriptionOfTheOwner(subscription) ? ConflictWithTheOwner(subscription)
                : null;
            if (error is null)
            {
                _subscriptions[index] = subscription;
            }

            return ValueTask.FromResult(error);
        }
    }

    /// <inheritdoc />
    public ValueTask<Failure?> DeleteAsync(Guid id, CancellationToken ct)
    {
        lock (_lock)
        {
            _subscriptions.RemoveAll(subscription => subscription.Id == id);
            return ValueTask.FromResult<Failure?>(null);
        }
    }

    private ValueTask<FailureOr<IReadOnlyList<Subscription>>> Matching(Predicate<Subscription> match)
    {
        lock (_lock)
        {
            return ValueTask.FromResult(FailureOr<IReadOnlyList<Subscription>>.ForValue(_subscriptions.FindAll(match)));
        }
    }

    /// <summary>The rules 2.4.1 to 2.4.3 of the subscription domain, in the lock of the store (D385).</summary>
    private bool ConflictsWithASubscriptionOfTheOwner(Subscription subscription) =>
        _subscriptions.Exists(stored =>
            stored.Id != subscription.Id
            && stored.Owner == subscription.Owner
            && stored.Type == subscription.Type
            && ((stored.Channel == subscription.Channel && stored.Recipients.Kind == subscription.Recipients.Kind)
                || (IsOptOutForAllChannels(subscription) && stored.Recipients.Kind == RecipientKind.ScopeUsers)
                || (subscription.Recipients.Kind == RecipientKind.ScopeUsers && IsOptOutForAllChannels(stored))));

    private static bool IsOptOutForAllChannels(Subscription subscription) =>
        subscription.Kind == SubscriptionKind.OptOut && subscription.Channel is null;

    private static Failure ConflictWithTheOwner(Subscription subscription) =>
        new(FailureTypes.Conflict, $"The change of subscription {subscription.Id} conflicts with a stored subscription of the owner for the message type {subscription.Type.Name} (rules 2.4.1 to 2.4.3).");
}
