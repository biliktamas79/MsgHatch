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

    /// <summary>Makes a store with the subscriptions of one query of a routing verification, with no conflict check (section 4.18).</summary>
    internal InMemorySubscriptionStore(IReadOnlyList<Subscription> subscriptions) => _subscriptions.AddRange(subscriptions);

    /// <inheritdoc />
    public ValueTask<ErrorOr<IReadOnlyList<Subscription>>> FindForDeliveryAsync(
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
    public ValueTask<ErrorOr<SubscriptionPage>> QueryAsync(SubscriptionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        lock (_lock)
        {
            return ValueTask.FromResult(ErrorOr<SubscriptionPage>.ForValue(SubscriptionPage.Of(_subscriptions.FindAll(query.Matches), query)));
        }
    }

    /// <inheritdoc />
    public ValueTask<ErrorOr<IReadOnlyList<SubscriptionCount>>> CountAsync(SubscriptionQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        lock (_lock)
        {
            return ValueTask.FromResult(ErrorOr<IReadOnlyList<SubscriptionCount>>.ForValue(SubscriptionCount.Of(_subscriptions.FindAll(query.Matches))));
        }
    }

    /// <inheritdoc />
    public ValueTask<ErrorOr<Subscription?>> GetAsync(Guid id, CancellationToken ct)
    {
        lock (_lock)
        {
            return ValueTask.FromResult(ErrorOr<Subscription?>.ForValue(_subscriptions.Find(subscription => subscription.Id == id)));
        }
    }

    /// <inheritdoc />
    public ValueTask<Error?> AddAsync(Subscription subscription, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        lock (_lock)
        {
            if (ConflictsWithASubscriptionOfTheOwner(subscription))
            {
                return ValueTask.FromResult<Error?>(ConflictWithTheOwner(subscription));
            }

            _subscriptions.Add(subscription);
            return ValueTask.FromResult<Error?>(null);
        }
    }

    /// <inheritdoc />
    public ValueTask<Error?> UpdateAsync(Subscription subscription, int expectedRevision, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        lock (_lock)
        {
            var index = _subscriptions.FindIndex(stored => stored.Id == subscription.Id);
            Error? error =
                index < 0 ? new Error(Errors.NotFound, $"The store has no subscription with the id {subscription.Id}.")
                : _subscriptions[index].Revision != expectedRevision
                    ? new Error(Errors.Conflict, $"The stored revision of subscription {subscription.Id} is {_subscriptions[index].Revision}, not the expected {expectedRevision}. Read the subscription again.")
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
    public ValueTask<Error?> DeleteAsync(Guid id, CancellationToken ct)
    {
        lock (_lock)
        {
            _subscriptions.RemoveAll(subscription => subscription.Id == id);
            return ValueTask.FromResult<Error?>(null);
        }
    }

    private ValueTask<ErrorOr<IReadOnlyList<Subscription>>> Matching(Predicate<Subscription> match)
    {
        lock (_lock)
        {
            return ValueTask.FromResult(ErrorOr<IReadOnlyList<Subscription>>.ForValue(_subscriptions.FindAll(match)));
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

    private static Error ConflictWithTheOwner(Subscription subscription) =>
        new(Errors.Conflict, $"The change of subscription {subscription.Id} conflicts with a stored subscription of the owner for the message type {subscription.Type.Name} (rules 2.4.1 to 2.4.3).");
}
