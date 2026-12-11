using MsgHatch.Domain.Failures;

namespace MsgHatch.Domain.Dispatch;

/// <summary>
/// What one dispatch loop claims and does for each message: the inbox, or the outbox of one channel (section 4.9).
/// A member returns a <see cref="Failure"/> or an <see cref="ItemResult"/> for a failure, and does not throw.
/// </summary>
/// <typeparam name="T">The message type.</typeparam>
internal interface IDispatchWork<T>
{
    DispatchTopic Topic { get; }

    /// <summary>The down state of the channel from the last claim, or null for the inbox and for an up channel (D436).</summary>
    ChannelDown? Down { get; }

    /// <summary>Runs before each claim of the claim loop, with the state that the last claim gave.</summary>
    ValueTask BeforeClaimAsync(CancellationToken ct);

    /// <summary>Runs before the claim of one batch, which has no state of an earlier claim.</summary>
    ValueTask BeforeBatchAsync(CancellationToken ct);

    ValueTask<FailureOr<ClaimResult<T>>> ClaimAsync(int maxCount, DateTime nowUtc, CancellationToken ct);

    /// <summary>
    /// Keeps what a claim tells, and gives the time at which the claim loop claims again with no signal, or null to
    /// wait only for a signal or a poll.
    /// </summary>
    DateTime? AfterClaim(ClaimResult<T> result);

    DateTime? LeaseUntilUtcOf(T message);

    /// <summary>Processes one claimed message, and records its result.</summary>
    /// <param name="message">The claimed message.</param>
    /// <param name="recordCt">The token of the record of a finished send or pipeline, which the stop does not cancel at once (D383).</param>
    /// <param name="ct">The stop token.</param>
    ValueTask<ItemResult> ProcessAsync(T message, CancellationToken recordCt, CancellationToken ct);

    /// <summary>
    /// Releases the claimed messages that got no <see cref="ProcessAsync"/> call, in the store of the work: at the stop
    /// (D457, D458), and for a lease that ends within the margin (D512).
    /// </summary>
    ValueTask<FailureOr<int>> ReleaseAsync(IReadOnlyList<T> messages, DateTime nowUtc, CancellationToken ct);
}

/// <summary>What a processed message counts as in a <see cref="DispatchSummary"/>.</summary>
internal enum ItemOutcome
{
    None,
    Succeeded,
    Retried,
    Failed,
}

/// <summary>The outcome of one processed message, and the time that the worker gives to its claim loop, or null (D103).</summary>
internal readonly record struct ItemResult(ItemOutcome Outcome, DateTime? GiveAtUtc)
{
    public static ItemResult None { get; } = new(ItemOutcome.None, GiveAtUtc: null);
}
