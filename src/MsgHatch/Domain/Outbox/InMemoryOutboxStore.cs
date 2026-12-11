using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Dispatch;
using MsgHatch.Domain.Failures;
using MsgHatch.Domain.Identity;
using MsgHatch.Domain.Management;

namespace MsgHatch.Domain.Outbox;

/// <summary>
/// The outbox in memory, for tests, demos, and a host with no database (D119). It is the dispatch store of all
/// tenants, and <see cref="For"/> gives the tenant store of one key. It is not durable: a restart loses each message.
/// It keeps the pending messages of each channel in an index in the claim order of D144, so a claim reads only the due
/// messages of its channel (A-17).
/// </summary>
// ponytail: not durable and for one process, use a storage package for production
public sealed class InMemoryOutboxStore
    : IOutboxDispatchStore, IOutboxHousekeepingStore, IChannelStateStore, IStoreHealthCheck
{
    /// <summary>The claim order of D144: by the due time, then by the order of the add.</summary>
    private static readonly Comparer<Due> _claimOrder = Comparer<Due>.Create(
        static (first, second) => first.AtUtc != second.AtUtc ? first.AtUtc.CompareTo(second.AtUtc) : first.Sequence.CompareTo(second.Sequence));

    private readonly Lock _lock = new();
    private readonly List<OutgoingMessage> _messages = [];
    private readonly Dictionary<Guid, Slot> _slots = [];
    private readonly Dictionary<ChannelId, SortedSet<Due>> _pending = [];
    private readonly Dictionary<Guid, List<PublishTry>> _tries = [];
    private readonly Dictionary<ChannelId, List<ChannelState>> _channelStates = [];
    private long _added;

    /// <summary>Gives the tenant store of one key. It reads and writes only the messages of its tenant.</summary>
    /// <param name="key">The tenant key.</param>
    /// <returns>The tenant store.</returns>
    public IOutboxStore For(TenantKey key) => new TenantStore(this, key);

    /// <summary>Gives a copy of the stored messages of all tenants, in the order of their insert.</summary>
    /// <returns>The stored messages.</returns>
    public IReadOnlyList<OutgoingMessage> GetMessages()
    {
        lock (_lock)
        {
            return [.. _messages];
        }
    }

    /// <summary>Gives a copy of the publish tries of one stored message, in the order of their record.</summary>
    /// <param name="outgoingMessageId">The id of the outgoing message.</param>
    /// <returns>The tries. An unknown id gives no tries.</returns>
    public IReadOnlyList<PublishTry> GetTries(Guid outgoingMessageId)
    {
        lock (_lock)
        {
            return _tries.TryGetValue(outgoingMessageId, out var tries) ? [.. tries] : [];
        }
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<ClaimResult<OutgoingMessage>>> ClaimDueAsync(
        ChannelId channel, int maxCount, DateTime nowUtc, TimeSpan lease, CancellationToken ct)
    {
        if (maxCount < 1)
        {
            return ValueTask.FromResult<FailureOr<ClaimResult<OutgoingMessage>>>(
                new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}."));
        }

        lock (_lock)
        {
            return ValueTask.FromResult(FailureOr<ClaimResult<OutgoingMessage>>.ForValue(
                LatestStateOf(channel)?.ToDown() is { } down
                    ? new ClaimResult<OutgoingMessage>([], NextDueAtUtc: null, down)
                    : Claim(channel, maxCount, nowUtc, nowUtc + lease)));
        }
    }

    /// <inheritdoc />
    public ValueTask<Failure?> RecordTryAsync(
        OutgoingMessage message, PublishTry publishTry, DateTime? nextTryAtUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(publishTry);
        lock (_lock)
        {
            if (!_slots.TryGetValue(message.Delivery.Id, out var slot))
            {
                return ValueTask.FromResult<Failure?>(
                    new Failure(FailureTypes.NotFound, $"The outbox has no outgoing message with the id {message.Delivery.Id:D}."));
            }

            var stored = _messages[slot.Position];
            if (stored.Delivery.TryCount == publishTry.TryNumber - 1)
            {
                Put(slot.Position, stored with { Delivery = AfterTry(stored.Delivery, publishTry, nextTryAtUtc) });
                TriesOf(stored.Delivery.Id).Add(publishTry);
            }

            return ValueTask.FromResult<Failure?>(null);
        }
    }

    /// <inheritdoc />
    /// <remarks>A released message goes back into the index of the pending messages in its claim order (A-17).</remarks>
    public ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<OutgoingMessage> messages, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messages);
        lock (_lock)
        {
            var released = 0;
            foreach (var message in messages)
            {
                if (_slots.TryGetValue(message.Delivery.Id, out var slot)
                    && _messages[slot.Position].Delivery.ReleasedAt(message.Delivery.LeaseUntilUtc, nowUtc) is { } delivery)
                {
                    Put(slot.Position, _messages[slot.Position] with { Delivery = delivery });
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
            var deleted = Remove(static message => message.Flags.HasFlag(MessageFlags.Test));
            return ValueTask.FromResult(FailureOr<int>.ForValue(deleted));
        }
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) =>
        ValueTask.FromResult(FailureOr<IReadOnlyList<MessageCount>>.ForValue(Count(query, tenant: null)));

    /// <inheritdoc />
    public ValueTask<FailureOr<int>> PurgeAsync(DateTime finishedBeforeUtc, int maxCount, CancellationToken ct)
    {
        if (maxCount < 1)
        {
            return ValueTask.FromResult<FailureOr<int>>(new Failure(FailureTypes.ValidationFailed, $"maxCount must be 1 or more. It is {maxCount}."));
        }

        lock (_lock)
        {
            HashSet<Guid> purged =
            [
                .. _messages
                    .Where(message => message.Delivery.FinishedBefore(finishedBeforeUtc))
                    .OrderBy(static message => message.Delivery.FinishedAtUtc())
                    .Take(maxCount)
                    .Select(static message => message.Delivery.Id),
            ];
            return ValueTask.FromResult(FailureOr<int>.ForValue(Remove(message => purged.Contains(message.Delivery.Id))));
        }
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<ChannelDown>>> GetDownChannelsAsync(CancellationToken ct)
    {
        lock (_lock)
        {
            return ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelDown>>.ForValue(
                [.. _channelStates.Values.Select(static rows => rows[^1].ToDown()).OfType<ChannelDown>()]));
        }
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<bool>> SetChannelDownAsync(ChannelDown down, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(down);
        lock (_lock)
        {
            return ValueTask.FromResult(ChannelState.Change(() => LatestStateOf(down.Channel), latest => ChannelState.AfterDown(latest, down), AddState));
        }
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<bool>> SetChannelUpAsync(ChannelId channel, ChannelDownReason? reason, DateTime upAtUtc, CancellationToken ct)
    {
        lock (_lock)
        {
            return ValueTask.FromResult(
                ChannelState.Change(() => LatestStateOf(channel), latest => ChannelState.AfterUp(latest, channel, reason, upAtUtc), AddState));
        }
    }

    /// <inheritdoc />
    public ValueTask<FailureOr<IReadOnlyList<ChannelState>>> GetChannelStatesAsync(DateTime fromUtc, CancellationToken ct)
    {
        lock (_lock)
        {
            return ValueTask.FromResult(FailureOr<IReadOnlyList<ChannelState>>.ForValue(
                ChannelState.NewestFirst(_channelStates.Values.SelectMany(static rows => rows), fromUtc)));
        }
    }

    /// <inheritdoc />
    /// <remarks>The in-memory store always answers (D441).</remarks>
    public ValueTask<Failure?> CheckHealthAsync(CancellationToken ct) => ValueTask.FromResult<Failure?>(null);

    /// <inheritdoc />
    public ValueTask<FailureOr<bool>> TryStartChannelCheckAsync(
        ChannelId channel, DateTime nowUtc, DateTime nextCheckAtUtc, CancellationToken ct)
    {
        lock (_lock)
        {
            var latest = LatestStateOf(channel);
            var due = latest is { Kind: ChannelStateKind.Down, Reason: ChannelDownReason.Errors } && latest.NextCheckAtUtc <= nowUtc;
            if (due)
            {
                var rows = _channelStates[channel];
                rows[^1] = latest! with { NextCheckAtUtc = nextCheckAtUtc };
            }

            return ValueTask.FromResult(FailureOr<bool>.ForValue(due));
        }
    }

    private MessagePage<OutgoingMessageSummary> Query(TenantKey key, OutboxQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        lock (_lock)
        {
            return MessagePage.Of(
                _messages.Where(message => message.Tenant == key.Tenant && query.Matches(message)),
                static message => message.Delivery, OutgoingMessageSummary.Of, query.After, query.Limit);
        }
    }

    private OutgoingMessageHistory? Get(TenantKey key, Guid id)
    {
        lock (_lock)
        {
            return _messages.Find(message => message.Delivery.Id == id && message.Tenant == key.Tenant) is { } message
                ? new OutgoingMessageHistory(message, _tries.TryGetValue(id, out var tries) ? [.. tries] : [])
                : null;
        }
    }

    /// <summary>Changes each message of the tenant with one of the ids, when the change gives a new message.</summary>
    private int Change(TenantKey key, IReadOnlyList<Guid> ids, Func<OutgoingMessage, OutgoingMessage?> change)
    {
        ArgumentNullException.ThrowIfNull(ids);
        lock (_lock)
        {
            var changed = 0;
            for (var position = 0; position < _messages.Count; position++)
            {
                var message = _messages[position];
                if (message.Tenant == key.Tenant && ids.Contains(message.Delivery.Id) && change(message) is { } result)
                {
                    Put(position, result);
                    changed++;
                }
            }

            return changed;
        }
    }

    /// <summary>Cancels a message, and records the cancel as a publish try with the next try number (D110).</summary>
    private OutgoingMessage? Cancelled(OutgoingMessage message, DateTime nowUtc)
    {
        if (message.Delivery.CancelledAt(nowUtc) is not { } cancelled)
        {
            return null;
        }

        var tryNumber = message.Delivery.TryCount + 1;
        TriesOf(message.Delivery.Id).Add(PublishTry.Cancel(message.Delivery.Id, tryNumber, nowUtc));
        return message with { Delivery = cancelled with { TryCount = tryNumber, LastTryAtUtc = nowUtc } };
    }

    private IReadOnlyList<MessageCount> Count(TrafficQuery query, TenantKey? tenant)
    {
        ArgumentNullException.ThrowIfNull(query);
        lock (_lock)
        {
            return MessageCount.Of(_messages
                .Where(message => (tenant is null || message.Tenant == tenant.Value.Tenant) && query.Matches(message.Delivery, message.Flags))
                .Select(static message => (message.Type, (ChannelId?)message.Channel, message.Delivery, message.Flags)));
        }
    }

    private ChannelState? LatestStateOf(ChannelId channel) => _channelStates.TryGetValue(channel, out var rows) ? rows[^1] : null;

    private bool AddState(ChannelState row)
    {
        if (!_channelStates.TryGetValue(row.Channel, out var rows))
        {
            _channelStates[row.Channel] = rows = [];
        }

        rows.Add(row);
        return true;
    }

    private ClaimResult<OutgoingMessage> Claim(ChannelId channel, int maxCount, DateTime nowUtc, DateTime leaseUntilUtc)
    {
        if (!_pending.TryGetValue(channel, out var pending))
        {
            return new ClaimResult<OutgoingMessage>([], NextDueAtUtc: null);
        }

        Due[] due = [.. pending.TakeWhile(item => item.AtUtc <= nowUtc).Take(maxCount)];
        var claimed = new List<OutgoingMessage>(due.Length);
        foreach (var item in due)
        {
            var position = _slots[item.Id].Position;
            var message = _messages[position];
            var leased = message with
            {
                Delivery = message.Delivery with
                {
                    NextTryAtUtc = leaseUntilUtc, LeaseUntilUtc = leaseUntilUtc, ClaimCount = message.Delivery.ClaimCount + 1,
                },
            };
            Put(position, leased);
            claimed.Add(leased);
        }

        return new ClaimResult<OutgoingMessage>(claimed, pending.Count == 0 ? null : pending.Min.AtUtc);
    }

    /// <summary>Replaces the stored message at a position, and keeps the index of the pending messages in step.</summary>
    private void Put(int position, OutgoingMessage message)
    {
        Unindex(_messages[position]);
        _messages[position] = message;
        Index(message);
    }

    private void Index(OutgoingMessage message)
    {
        if (message.Delivery.Status == DeliveryStatus.Pending)
        {
            if (!_pending.TryGetValue(message.Channel, out var pending))
            {
                _pending[message.Channel] = pending = new SortedSet<Due>(_claimOrder);
            }

            pending.Add(DueOf(message));
        }
    }

    private void Unindex(OutgoingMessage message)
    {
        if (message.Delivery.Status == DeliveryStatus.Pending)
        {
            _pending[message.Channel].Remove(DueOf(message));
        }
    }

    private Due DueOf(OutgoingMessage message) =>
        new(message.Delivery.NextTryAtUtc, _slots[message.Delivery.Id].Sequence, message.Delivery.Id);

    /// <summary>Removes the matching messages with their tries, and gives the stored messages their new positions.</summary>
    private int Remove(Predicate<OutgoingMessage> match)
    {
        OutgoingMessage[] removed = [.. _messages.Where(message => match(message))];
        foreach (var message in removed)
        {
            Unindex(message);
            _slots.Remove(message.Delivery.Id);
            _tries.Remove(message.Delivery.Id);
        }

        _messages.RemoveAll(match);
        for (var position = 0; position < _messages.Count; position++)
        {
            var id = _messages[position].Delivery.Id;
            _slots[id] = _slots[id] with { Position = position };
        }

        return removed.Length;
    }

    private static DeliveryState AfterTry(DeliveryState delivery, PublishTry publishTry, DateTime? nextTryAtUtc)
    {
        var status = publishTry.StatusAfter(nextTryAtUtc);
        return delivery with
        {
            Status = status,
            TryCount = publishTry.TryNumber,
            LastTryAtUtc = publishTry.FinishedAtUtc,
            NextTryAtUtc = status == DeliveryStatus.Pending ? nextTryAtUtc!.Value : delivery.NextTryAtUtc,
            LeaseUntilUtc = null,
            LastError = publishTry.ErrorText(),
        };
    }

    private List<PublishTry> TriesOf(Guid id)
    {
        if (!_tries.TryGetValue(id, out var tries))
        {
            tries = [];
            _tries.Add(id, tries);
        }

        return tries;
    }

    private Failure? Add(TenantKey key, IReadOnlyList<OutgoingMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (messages.FirstOrDefault(message => message.Tenant != key.Tenant) is { } other)
        {
            return new Failure(
                FailureTypes.ValidationFailed,
                $"The tenant of each message must be the tenant of the key of the store, {key.Tenant?.Value ?? "none"}. The message {other.Delivery.Id:D} has the tenant {other.Tenant?.Value ?? "none"}.");
        }

        lock (_lock)
        {
            foreach (var message in messages.Where(message => !_slots.ContainsKey(message.Delivery.Id)))
            {
                _slots.Add(message.Delivery.Id, new Slot(_messages.Count, _added++));
                _messages.Add(message);
                Index(message);
            }
        }

        return null;
    }

    /// <summary>The position of a stored message in the list, and the order of its add.</summary>
    private readonly record struct Slot(int Position, long Sequence);

    /// <summary>A pending message of the index, with its due time and the order of its add.</summary>
    private readonly record struct Due(DateTime AtUtc, long Sequence, Guid Id);

    private sealed class TenantStore(InMemoryOutboxStore store, TenantKey key) : IOutboxStore
    {
        public ValueTask<Failure?> AddAsync(IReadOnlyList<OutgoingMessage> messages, CancellationToken ct) =>
            ValueTask.FromResult(store.Add(key, messages));

        public ValueTask<FailureOr<MessagePage<OutgoingMessageSummary>>> QueryAsync(OutboxQuery query, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<MessagePage<OutgoingMessageSummary>>.ForValue(store.Query(key, query)));

        public ValueTask<FailureOr<OutgoingMessageHistory?>> GetAsync(Guid id, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<OutgoingMessageHistory?>.ForValue(store.Get(key, id)));

        public ValueTask<FailureOr<IReadOnlyList<MessageCount>>> CountAsync(TrafficQuery query, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<IReadOnlyList<MessageCount>>.ForValue(store.Count(query, key)));

        public ValueTask<FailureOr<int>> RetryAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, int addedTries, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<int>.ForValue(store.Change(
                key, ids, message => message.Delivery.RetriedAt(nowUtc, addedTries) is { } delivery ? message with { Delivery = delivery } : null)));

        public ValueTask<FailureOr<int>> CancelAsync(IReadOnlyList<Guid> ids, DateTime nowUtc, CancellationToken ct) =>
            ValueTask.FromResult(FailureOr<int>.ForValue(store.Change(key, ids, message => store.Cancelled(message, nowUtc))));
    }
}
