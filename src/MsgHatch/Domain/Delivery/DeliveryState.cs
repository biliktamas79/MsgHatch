namespace MsgHatch.Domain.Delivery;

/// <summary>The retry summary of one inbox or outbox item (D19). All times are UTC.</summary>
public readonly record struct DeliveryState
{
    /// <summary>The id of the item.</summary>
    public required Guid Id { get; init; }

    /// <summary>The status.</summary>
    public required DeliveryStatus Status { get; init; }

    /// <summary>The number of tries so far.</summary>
    public required int TryCount { get; init; }

    /// <summary>The maximum number of tries.</summary>
    public required int MaxTryCount { get; init; }

    /// <summary>The time when the item was made.</summary>
    public required DateTime CreatedAtUtc { get; init; }

    /// <summary>The finish time of the last try, or null.</summary>
    public required DateTime? LastTryAtUtc { get; init; }

    /// <summary>The time when the item is due.</summary>
    public required DateTime NextTryAtUtc { get; init; }

    /// <summary>The end of the lease of a claimed item, or null.</summary>
    public required DateTime? LeaseUntilUtc { get; init; }

    /// <summary>The expiry, or null for no expiry.</summary>
    public required DateTime? ExpiresAtUtc { get; init; }

    /// <summary>The text of the last error, or null.</summary>
    public required string? LastError { get; init; }

    /// <summary>
    /// The number of the claims of the item that no release gave back (D515). A claim adds 1, and a release of a claimed item
    /// that did not start subtracts 1. A recorded try does not change it.
    /// </summary>
    public int ClaimCount { get; init; }

    /// <summary>
    /// Tells whether the item finished before a time, so that a purge can delete it (D128): its status is
    /// <see cref="DeliveryStatus.Done"/>, <see cref="DeliveryStatus.Failed"/>, or <see cref="DeliveryStatus.Cancelled"/>,
    /// and its finish time is before the time. The finish time is <see cref="LastTryAtUtc"/>, or
    /// <see cref="CreatedAtUtc"/> for an item with no try.
    /// </summary>
    /// <param name="timeUtc">The time.</param>
    /// <returns>True when the item finished before the time.</returns>
    public bool FinishedBefore(DateTime timeUtc) =>
        Status is DeliveryStatus.Done or DeliveryStatus.Failed or DeliveryStatus.Cancelled && FinishedAtUtc() < timeUtc;

    /// <summary>Tells whether a claim leased the item, and the lease did not end at <paramref name="nowUtc"/>.</summary>
    /// <param name="nowUtc">The current time.</param>
    /// <returns>True for an active lease.</returns>
    public bool HasActiveLease(DateTime nowUtc) => LeaseUntilUtc > nowUtc;

    /// <summary>
    /// Gives the state after a retry (D111), or null when the retry rules skip the item: a failed item gets the status
    /// <see cref="DeliveryStatus.Pending"/>, the next try time <paramref name="nowUtc"/>, and <see cref="TryCount"/>
    /// plus <paramref name="addedTries"/> as its <see cref="MaxTryCount"/>. Its <see cref="ClaimCount"/> becomes its
    /// <see cref="TryCount"/>, so the item gets its claims with no recorded try again (D515). A pending item with no active
    /// lease is due at <paramref name="nowUtc"/>, and keeps its claim count. A done or cancelled item, an item with an
    /// active lease, and an item whose expiry is at or before <paramref name="nowUtc"/> do not change.
    /// </summary>
    /// <param name="nowUtc">The current time.</param>
    /// <param name="addedTries">The number of new tries of a failed item.</param>
    /// <returns>The new state, or null for no change.</returns>
    public DeliveryState? RetriedAt(DateTime nowUtc, int addedTries) =>
        ExpiresAtUtc <= nowUtc || HasActiveLease(nowUtc) ? null
        : Status switch
        {
            DeliveryStatus.Failed => this with
            {
                Status = DeliveryStatus.Pending, NextTryAtUtc = nowUtc, MaxTryCount = TryCount + addedTries, LeaseUntilUtc = null,
                ClaimCount = TryCount,
            },
            DeliveryStatus.Pending => this with { NextTryAtUtc = nowUtc, LeaseUntilUtc = null },
            _ => null,
        };

    /// <summary>
    /// Gives the state after a cancel (D110), or null when the cancel rules skip the item: only a pending item with no
    /// active lease gets the status <see cref="DeliveryStatus.Cancelled"/>. It keeps its tries and its last error.
    /// </summary>
    /// <param name="nowUtc">The current time.</param>
    /// <returns>The new state, or null for no change.</returns>
    public DeliveryState? CancelledAt(DateTime nowUtc) =>
        Status == DeliveryStatus.Pending && !HasActiveLease(nowUtc)
            ? this with { Status = DeliveryStatus.Cancelled, LeaseUntilUtc = null }
            : null;

    /// <summary>
    /// Gives the state after the release of a claimed item that did not start (D457), or null when the release skips the
    /// item: when <paramref name="claimedLeaseUntilUtc"/> is not null and equals <see cref="LeaseUntilUtc"/>, the check of
    /// D373, the item is due at <paramref name="nowUtc"/> and has no lease, and its <see cref="ClaimCount"/> is 1 less,
    /// so the claim that did not start does not count (D515). It keeps each other value: its tries, its last try time, its
    /// last error, and its status.
    /// </summary>
    /// <param name="claimedLeaseUntilUtc">The lease end of the item, as its claim gave it.</param>
    /// <param name="nowUtc">The current time.</param>
    /// <returns>The new state, or null for no change.</returns>
    public DeliveryState? ReleasedAt(DateTime? claimedLeaseUntilUtc, DateTime nowUtc) =>
        claimedLeaseUntilUtc is not null && claimedLeaseUntilUtc == LeaseUntilUtc
            ? this with { NextTryAtUtc = nowUtc, LeaseUntilUtc = null, ClaimCount = ClaimCount - 1 }
            : null;

    /// <summary>Gives the finish time of a finished item: <see cref="LastTryAtUtc"/>, or <see cref="CreatedAtUtc"/> for an item with no try.</summary>
    /// <returns>The finish time.</returns>
    public DateTime FinishedAtUtc() => LastTryAtUtc ?? CreatedAtUtc;
}
