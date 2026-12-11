using MsgHatch.Domain.Delivery;
using MsgHatch.Domain.Time;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// The ends of the leases of the claims of one outbox loop (A-2). A send ends at the end of the lease of its message minus
/// <see cref="DispatchOptions.LeaseSafetyMargin"/>, so a send that does not end, for example to a slow SignalR client,
/// holds a worker only until then. A claim gives the same lease to each of its messages, so the sends of one claim share
/// one <see cref="LeaseEnd"/>: a claim allocates one timer, and a send allocates nothing for its time limit and takes no
/// lock.
/// </summary>
internal sealed class LeaseEnds(DispatchOptions options, TimeProvider time)
{
    private readonly Lock _lock = new();
    private readonly List<LeaseEnd> _ends = [];
    private volatile LeaseEnd? _newest;

    /// <summary>
    /// Rents the lease end of a message for one send, or gives no end for a message with no lease. The send returns it with
    /// a dispose of the result.
    /// </summary>
    public LeaseUse Rent(OutgoingMessage message, CancellationToken ct)
    {
        if (message.Delivery.LeaseUntilUtc is not { } leaseUntilUtc)
        {
            return default;
        }

        if (_newest is { } newest && newest.IsFor(leaseUntilUtc, ct) && newest.TryRent())
        {
            return new LeaseUse(newest);
        }

        lock (_lock)
        {
            if (Find(leaseUntilUtc, ct) is { } known && known.TryRent())
            {
                return new LeaseUse(known);
            }

            var created = new LeaseEnd(leaseUntilUtc, SendTimeUntil(leaseUntilUtc), time, ct);
            created.TryRent();
            _ends.Add(created);
            _newest = created;
            DisposeTheOldWithNoSend();
            return new LeaseUse(created);
        }
    }

    private LeaseEnd? Find(DateTime leaseUntilUtc, CancellationToken ct)
    {
        foreach (var end in _ends)
        {
            if (end.IsFor(leaseUntilUtc, ct))
            {
                return end;
            }
        }

        return null;
    }

    /// <summary>
    /// Disposes each end with no send in flight, except the newest end. The loop queues the messages of a claim before the
    /// messages of the next claim, so an older end gets few new sends. So the list holds only the ends of the sends in
    /// flight and the newest end.
    /// </summary>
    private void DisposeTheOldWithNoSend()
    {
        for (var index = _ends.Count - 2; index >= 0; index--)
        {
            if (_ends[index].TryRetire())
            {
                _ends[index].Dispose();
                _ends.RemoveAt(index);
            }
        }
    }

    /// <summary>
    /// Gives the time until the end of the lease minus the margin, at most <see cref="DispatchOptions.Lease"/>. A stored
    /// lease that ends later than a claim of this host sets, for example after a clock skew, so gets no delay above the
    /// limit of a timer, which is about 49 days.
    /// </summary>
    private TimeSpan SendTimeUntil(DateTime leaseUntilUtc)
    {
        var untilTheMargin = leaseUntilUtc - options.LeaseSafetyMargin - time.GetUtcNowDateTime();
        return untilTheMargin <= TimeSpan.Zero ? TimeSpan.Zero
            : untilTheMargin < options.Lease ? untilTheMargin
            : options.Lease;
    }

    /// <summary>The lease end of one send, which the dispose returns.</summary>
    internal readonly struct LeaseUse(LeaseEnd? end) : IDisposable
    {
        /// <summary>Gives the token of the send: the token of the lease end, or the stop token for a message with no lease.</summary>
        public CancellationToken TokenOr(CancellationToken ct) => end?.Token ?? ct;

        /// <summary>True when the lease minus the margin ended.</summary>
        public bool HasEnded => end is { HasEnded: true };

        public void Dispose() => end?.Return();
    }
}

/// <summary>
/// The end of one lease for the sends of one stop token: a timed source, and a source linked to the stop token. It counts
/// its sends in flight, and only an end with no send in flight retires, so a send never holds a disposed end.
/// </summary>
internal sealed class LeaseEnd : IDisposable
{
    private const int _retired = int.MinValue;

    private readonly CancellationTokenSource _lease;
    private readonly CancellationTokenSource _send;
    private readonly DateTime _leaseUntilUtc;
    private readonly CancellationToken _stop;
    private int _sends;

    public LeaseEnd(DateTime leaseUntilUtc, TimeSpan sendTime, TimeProvider time, CancellationToken stop)
    {
        _leaseUntilUtc = leaseUntilUtc;
        _stop = stop;
        _lease = new CancellationTokenSource(sendTime, time);
        _send = CancellationTokenSource.CreateLinkedTokenSource(stop, _lease.Token);
        Token = _send.Token;
    }

    /// <summary>The token of a send: cancelled at the stop, or at the end of the lease minus the margin.</summary>
    public CancellationToken Token { get; }

    /// <summary>True when the lease minus the margin ended.</summary>
    public bool HasEnded => _lease.IsCancellationRequested;

    public bool IsFor(DateTime leaseUntilUtc, CancellationToken stop) => _leaseUntilUtc == leaseUntilUtc && _stop == stop;

    /// <summary>Counts one more send, or gives false for a retired end. A retired end stays below 0.</summary>
    public bool TryRent() => Interlocked.Increment(ref _sends) > 0;

    public void Return() => Interlocked.Decrement(ref _sends);

    /// <summary>Retires the end when it has no send in flight, so no later rent gets it.</summary>
    public bool TryRetire() => Interlocked.CompareExchange(ref _sends, _retired, 0) == 0;

    public void Dispose()
    {
        _send.Dispose();
        _lease.Dispose();
    }
}
