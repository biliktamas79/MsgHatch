using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;

namespace MsgHatch.Domain.Inbox;

/// <summary>
/// The inbox in memory, for tests, demos, and a host with no database (D119). It is the dispatch store of all
/// tenants, and <see cref="For"/> gives the tenant store of one key. It is not durable: a restart loses each message.
/// </summary>
// ponytail: not durable and for one process, use a storage package for production
public sealed class InMemoryInboxStore : IInboxDispatchStore, IInboxHousekeepingStore, IStoreHealthCheck
{
    private readonly Lock _lock = new();
    private readonly List<ReceivedMessage> _messages = [];
    private readonly HashSet<(TenantId? Tenant, Guid Id)> _keys = [];

    /// <summary>Gives the tenant store of one key. It reads and writes only the messages of its tenant.</summary>
    /// <param name="key">The tenant key.</param>
    /// <returns>The tenant store.</returns>
    public IInboxStore For(TenantKey key) => new TenantStore(this, key);

    /// <summary>Gives a copy of the stored messages of all tenants, in the order of their insert.</summary>
    /// <returns>The stored messages.</returns>
    public IReadOnlyList<ReceivedMessage> GetMessages()
    {
        lock (_lock)
        {
            return [.. _messages];
        }
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<ClaimResult<ReceivedMessage>>> ClaimDueAsync(
        int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct)
    {
        if (maxCount < 1)
        {
            return ValueTask.FromResult<FailureOr<ClaimResult<ReceivedMessage>>>(
                new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}."));
        }

        lock (_lock)
        {
            return ValueTask.FromResult(FailureOr<ClaimResult<ReceivedMessage>>.ForValue(Claim(maxCount, nowUtc, nowUtc + lease)));
        }
    }

    /// <inheritdoc />
    public ValueTask<Failure?> CompleteAsync(ReceivedMessage message, DateTime triedAtUtc, CancellationToken ct) =>
        ValueTask.FromResult(Update(message, delivery => delivery with
        {
            Status = DeliveryStatus.Done,
            TryCount = delivery.TryCount + 1,
            LastTryAtUtc = triedAtUtc,
            LeaseUntilUtc = null,
        }));

    /// <inheritdoc />
    public ValueTask<Failure?> FailAsync(
        ReceivedMessage message, string error, DateTime triedAtUtc, DateTime? nextTryAtUtc, CancellationToken ct) =>
        ValueTask.FromResult(Update(message, delivery => delivery with
        {
            Status = nextTryAtUtc is null ? DeliveryStatus.Failed : DeliveryStatus.Pending,
            TryCount = delivery.TryCount + 1,
            LastTryAtUtc = triedAtUtc,
            NextTryAtUtc = nextTryAtUtc ?? delivery.NextTryAtUtc,
            LeaseUntilUtc = null,
            LastError = error,
        }));

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<ReceivedMessage> messages, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messages);
        lock (_lock)
        {
            var released = 0;
            foreach (var message in messages)
            {
                var position = _messages.FindIndex(stored => KeyOf(stored) == KeyOf(message));
                if (position >= 0 && _messages[position].Delivery.ReleasedAt(message.Delivery.LeaseUntilUtc, nowUtc) is { } delivery)
                {
                    _messages[position] = _messages[position] with { Delivery = delivery };
                    released++;
                }
            }

            return ValueTask.FromResult(FailureOr<int>.ForValue(released));
        }
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> DeleteTestDataAsync(CancellationToken ct)
    {
        lock (_lock)
        {
            var deleted = _messages.RemoveAll(static message => message.Flags.HasFlag(MessageFlags.Test));
            _keys.IntersectWith(_messages.Select(static message => KeyOf(message)));
            return ValueTask.FromResult(FailureOr<int>.ForValue(deleted));
        }
    }

    /// <inheritdoc />
    /// <remarks>The in-memory store always answers (D441).</remarks>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct)
    {
        if (maxCount < 1)
        {
            return ValueTask.FromResult<FailureOr<int>>(new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}."));
        }

        lock (_lock)
        {
            HashSet<(TenantId? Tenant, Guid Id)> purged =
            [
                .. _messages
                    .Where(message => message.Delivery.FinishedBefore(finishedBeforeUtc))
                    .OrderBy(static message => message.Delivery.FinishedAtUtc())
                    .Take(maxCount)
                    .Select(static message => KeyOf(message)),
            ];
            _messages.RemoveAll(message => purged.Contains(KeyOf(message)));
            _keys.ExceptWith(purged);
            return ValueTask.FromResult(FailureOr<int>.ForValue(purged.Count));
        }
    }

    private MessagePage<ReceivedMessageSummary> Query(TenantKey key, InboxQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        lock (_lock)
        {
            return MessagePage.Of(
                _messages.Where(message => message.Tenant == key.Tenant && query.Matches(message)),
                static message => message.Delivery, ReceivedMessageSummary.Of, query.After, query.Limit);
        }
    }

    private ReceivedMessage? Get(TenantKey key, Guid id)
    {
        lock (_lock)
        {
            return _messages.Find(message => KeyOf(message) == (key.Tenant, id));
        }
    }

    private IReadOnlyList<MessageCount> Count(TenantKey key, TrafficQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        lock (_lock)
        {
            return MessageCount.Of(_messages
                .Where(message => message.Tenant == key.Tenant && query.Matches(message.Delivery, message.Flags))
                .Select(static message => (message.Type, (ChannelId?)null, message.Delivery, message.Flags)));
        }
    }

    /// <summary>Changes the delivery state of each message of the tenant with one of the ids, when the change gives a new state.</summary>
    private int Change(TenantKey key, IReadOnlyList<Guid> ids, Func<DeliveryState, DeliveryState?> change)
    {
        ArgumentNullException.ThrowIfNull(ids);
        lock (_lock)
        {
            var changed = 0;
            for (var position = 0; position < _messages.Count; position++)
            {
                var message = _messages[position];
                if (message.Tenant == key.Tenant && ids.Contains(message.Delivery.Id) && change(message.Delivery) is { } delivery)
                {
                    _messages[position] = message with { Delivery = delivery };
                    changed++;
                }
            }

            return changed;
        }
    }

    private ClaimResult<ReceivedMessage> Claim(int maxCount, DateTime nowUtc, DateTime leaseUntilUtc)
    {
        int[] due =
        [
            .. _messages
                .Select(static (message, position) => (message, position))
                .Where(item => item.message.Delivery.Status == DeliveryStatus.Pending && item.message.Delivery.NextTryAtUtc <= nowUtc)
                .OrderBy(static item => item.message.Delivery.NextTryAtUtc)
                .Take(maxCount)
                .Select(static item => item.position),
        ];
        foreach (var position in due)
        {
            var message = _messages[position];
            _messages[position] = message with
            {
                Delivery = message.Delivery with
                {
                    NextTryAtUtc = leaseUntilUtc, LeaseUntilUtc = leaseUntilUtc, ClaimCount = message.Delivery.ClaimCount + 1,
                },
            };
        }

        var nextDueAtUtc = _messages
            .Where(static message => message.Delivery.Status == DeliveryStatus.Pending)
            .Select(static message => (DateTime?)message.Delivery.NextTryAtUtc)
            .Min();
        return new ClaimResult<ReceivedMessage>([.. due.Select(position => _messages[position])], nextDueAtUtc);
    }

    private Failure? Update(ReceivedMessage message, Func<DeliveryState, DeliveryState> change)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (_lock)
        {
            var position = _messages.FindIndex(stored => KeyOf(stored) == KeyOf(message));
            if (position < 0)
            {
                return new Failure(FailureTypes.NotFound, $"The inbox has no received message with the id {message.Delivery.Id:D}.");
            }

            if (_messages[position].Delivery.LeaseUntilUtc != message.Delivery.LeaseUntilUtc)
            {
                return new Failure(
                    FailureTypes.Conflict, $"The lease of the claim of the received message {message.Delivery.Id:D} ended, and another claim has the message.");
            }

            _messages[position] =_messages[position] with { Delivery = change(_messages[position].Delivery) };
            return null;
        }
    }

    private Failure? Add(TenantKey key, ReceivedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Tenant != key.Tenant)
        {
            return new Failure(
                FailureTypes.ValidationFailed,
                $"The tenant of the message {message.Delivery.Id:D} must be the tenant of the key of the store, {key.Tenant?.Value ?? "none"}. It is {message.Tenant?.Value ?? "none"}.");
        }

        lock (_lock)
        {
            if (_keys.Add(KeyOf(message)))
            {
                _messages.Add(message);
            }
        }

        return null;
    }

    private static (TenantId? Tenant, Guid Id) KeyOf(ReceivedMessage message) => (message.Tenant, message.Delivery.Id);

    private sealed class TenantStore(InMemoryInboxStore store, TenantKey key) : IInboxStore
    {
        public ValueTask<Failure?> AddAsync(ReceivedMessage message, CancellationToken ct) =>
            ValueTask.FromResult(store.Add(key, message));

        public ValueTask<FailureOr<MessagePage<ReceivedMessageSummary>>> QueryAsync(InboxQuery query, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<MessagePage<ReceivedMessageSummary>>.ForValue(store.Query(key, query)));

        public ValueTask<FailureOr<ReceivedMessage?>> GetAsync(Guid id, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<ReceivedMessage?>.ForValue(store.Get(key, id)));

        public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<IReadOnlyList<MessageCount>>.ForValue(store.Count(key, query)));

        public ValueTask<FailureOr<int>> RetryAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, int addedTries, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<int>.ForValue(store.Change(key, ids, delivery => delivery.RetriedAt(nowUtc, addedTries))));

        public ValueTask<FailureOr<int>> CancelAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<int>.ForValue(store.Change(key, ids, delivery => delivery.CancelledAt(nowUtc))));
    }
}
